using System.Net;
using CloneDeploy_Agent.Contracts;
using Lextm.SharpSnmpLib;
using Lextm.SharpSnmpLib.Messaging;
using Lextm.SharpSnmpLib.Security;

namespace CloneDeploy_Agent.Monitoring;

internal static partial class SnmpRunner
{
    private static double? Number(ISnmpData? value) => value switch
    {
        Integer32 i => i.ToInt32(),
        Gauge32 g => g.ToUInt32(),
        Counter32 c => c.ToUInt32(),
        Counter64 c => c.ToUInt64(),
        _ => null
    };

    private static async Task<SnmpHardware?> HardwareAsync(SnmpHardwarePlan plan, SnmpInterfaces? interfaces,
        IPEndPoint endpoint, ISnmpMessage previous, IPrivacyProvider privacy, CancellationToken ct)
    {
        double? cpu = null, memory = null, temperature = null, watts = null, budget = null;
        const string mib = "1.3.6.1.2.1.";
        const string cisco = "1.3.6.1.4.1.9.9.";
        var user = previous.Parameters.UserName;
        var v2 = previous.Version == VersionCode.V2;
        var remaining = 160;
        var cache = new Dictionary<string, Dictionary<string, ISnmpData>>();
        var wanted = plan.Metrics.Where(m => m.Source == MetricSource.Column)
            .SelectMany(m => new[] { m.Oid, m.CapacityOid, m.LabelOid }).OfType<string>().ToHashSet();
        // Walk fixed, single-index columns together. Never join sparse columns by position alone.
        async Task<List<(int Index, ISnmpData?[] Cells)>> Rows(params string[] columns)
        {
            try
            {
                var rows = await Walk(columns);
                // Keep complete shared columns only. A sparse secondary column needs its own walk.
                if (rows.Count is > 0 and <= 128 && wanted.Count != 0)
                {
                    for (var i = 0; i < columns.Length; i++)
                        if (wanted.Contains(columns[i]) && rows.All(r => r.Cells[i] != null))
                            cache[columns[i]] = rows.ToDictionary(r => r.Index.ToString(System.Globalization.CultureInfo.InvariantCulture), r => r.Cells[i]!);
                }
                return rows;
            }
            catch (Exception) { return []; } // Failure of one optional table must not discard the others.
        }

        async Task<List<(int Index, ISnmpData?[] Cells)>> Walk(string[] columns)
        {
            List<(int, ISnmpData?[])> rows = [];
            var cursor = 0;
            int size = 24 / columns.Length;
            while (remaining-- > 0 && !ct.IsCancellationRequested)
            {
                var vars = columns.Select(c => new Variable(new ObjectIdentifier($"{c}.{cursor}"))).ToList();
                var query = v2
                    ? new GetBulkRequestMessage(Messenger.NextRequestId, VersionCode.V2, user, 0, size, vars)
                    : new GetBulkRequestMessage(VersionCode.V3, Messenger.NextMessageId, Messenger.NextRequestId,
                        user, OctetString.Empty, 0, size, vars, privacy, Messenger.MaxMessageSize, previous);
                using var page = CancellationTokenSource.CreateLinkedTokenSource(ct);
                if (plan.Cisco) page.CancelAfter(TimeSpan.FromSeconds(1));
                var response = await query.GetResponseAsync(endpoint, page.Token);
                if (!Matches(query, response)) return [];
                var error = (ErrorCode)response.Pdu().ErrorStatus.ToInt32();
                if (error == ErrorCode.TooBig && size > 1) { size /= 2; continue; }
                var fields = response.Variables();
                if (error != ErrorCode.NoError || fields.Count > size * columns.Length) return [];
                var start = cursor;
                for (var i = 0; i < fields.Count; i += columns.Length)
                {
                    var key = fields[i];
                    var oid = key.Id.ToString();
                    if (key.Data.TypeCode == SnmpType.EndOfMibView ||
                        !oid.StartsWith(columns[0] + ".", StringComparison.Ordinal)) return rows;
                    if (i + columns.Length > fields.Count) break;
                    if (!int.TryParse(oid.AsSpan(columns[0].Length + 1), out int index) ||
                        index <= cursor || rows.Count >= SnmpInterfaces.MaxRows) return [];
                    cursor = index;
                    var cells = new ISnmpData?[columns.Length];
                    for (var j = 0; j < columns.Length; j++)
                        if (fields[i + j].Id.ToString() == $"{columns[j]}.{index}") cells[j] = fields[i + j].Data;
                    rows.Add((index, cells));
                }
                if (cursor == start) return [];
                previous = response;
            }
            return []; // Never report partial totals.
        }

        async Task ReadSensors(string sensor)
        {
            foreach (var (_, c) in await Rows(sensor + "1", sensor + "2", sensor + "3", sensor + "4", sensor + "5"))
            {
                if (Number(c[0]) != 8 || Number(c[4]) != 1 || Number(c[1]) is not (>= 1 and <= 17) ||
                    Number(c[2]) is not (>= -8 and <= 9) || Number(c[3]) is not (> -1e9 and < 1e9)) continue;
                // Negative precision denotes accurate digits, not a decimal shift (RFC 3433).
                var decimals = Math.Max(0, Number(c[2])!.Value);
                var value = Number(c[3]) * Math.Pow(10, (Number(c[1])!.Value - 9) * 3 - decimals);
                if (value is >= -273.15 and <= 1000 && (temperature == null || value > temperature)) temperature = value;
            }
        }

        async Task<Dictionary<string, double?>> Scalars(params string?[] requested)
        {
            var ids = requested.Where(s => !string.IsNullOrEmpty(s)).Distinct().ToArray();
            if (ids.Length == 0) return [];
            try
            {
                var vars = ids.Select(s => new Variable(new ObjectIdentifier(s!))).ToList();
                var query = v2
                    ? new GetRequestMessage(Messenger.NextRequestId, VersionCode.V2, user, vars)
                    : new GetRequestMessage(VersionCode.V3, Messenger.NextMessageId, Messenger.NextRequestId,
                        user, OctetString.Empty, vars, privacy, Messenger.MaxMessageSize, previous);
                var response = await query.GetResponseAsync(endpoint, ct);
                if (Matches(query, response) && response.Pdu().ErrorStatus.ToInt32() == 0 &&
                    response.Variables().Select(v => v.Id.ToString()).SequenceEqual(ids))
                {
                    previous = response;
                    return response.Variables().ToDictionary(v => v.Id.ToString(), v => Number(v.Data));
                }
            }
            catch (Exception) { /* Preserve independent table readings. */ }
            return [];
        }

        var truncated = false;
        var readings = new List<TemplateReading>();
        var scalars = new Dictionary<string, double?>();
        async Task Fetch(params string?[] requested)
        {
            foreach (var batch in requested.OfType<string>().Where(id => id.Length > 0 && !scalars.ContainsKey(id)).Distinct().Chunk(12))
            {
                if (ct.IsCancellationRequested) break;
                var received = await Scalars(batch);
                // A device can reject a large GET even when individual OIDs are supported.
                if (received.Count == 0 && batch.Length > 4 && !ct.IsCancellationRequested)
                {
                    foreach (var group in batch.Chunk(4))
                        foreach (var pair in await Scalars(group)) scalars[pair.Key] = pair.Value;
                }
                else foreach (var pair in received) scalars[pair.Key] = pair.Value;
            }
        }

        async Task ReadMetrics()
        {
            var single = plan.Metrics.Where(m => m.Source == MetricSource.Scalar).ToArray();
            await Fetch(single.SelectMany(m => new[] { m.Oid, m.CapacityOid }).ToArray());
            foreach (var m in single)
                if (scalars.GetValueOrDefault(m.Oid) is double value)
                    readings.Add(new(m.Key, value, scalars.GetValueOrDefault(m.CapacityOid ?? "")));

            // Read each table column once. Join by the full suffix, including multi-part printer indexes.
            async Task<Dictionary<string, ISnmpData>> Column(string? root)
            {
                if (string.IsNullOrEmpty(root)) return [];
                if (cache.TryGetValue(root, out var stored)) return stored;
                var cells = cache[root] = new();
                var cursor = root;
                int size = 16;
                try
                {
                    while (remaining-- > 0 && !ct.IsCancellationRequested)
                    {
                        var vars = new List<Variable> { new(new ObjectIdentifier(cursor)) };
                        var query = v2
                            ? new GetBulkRequestMessage(Messenger.NextRequestId, VersionCode.V2, user, 0, size, vars)
                            : new GetBulkRequestMessage(VersionCode.V3, Messenger.NextMessageId, Messenger.NextRequestId,
                                user, OctetString.Empty, 0, size, vars, privacy, Messenger.MaxMessageSize, previous);
                        var reply = await query.GetResponseAsync(endpoint, ct);
                        if (!Matches(query, reply)) break;
                        var code = (ErrorCode)reply.Pdu().ErrorStatus.ToInt32();
                        if (code == ErrorCode.TooBig && size > 1) { size /= 2; continue; }
                        if (code != ErrorCode.NoError || reply.Variables().Count is 0 || reply.Variables().Count > size) break;
                        previous = reply;
                        foreach (var field in reply.Variables())
                        {
                            var oid = field.Id.ToString();
                            if (field.Data.TypeCode == SnmpType.EndOfMibView || !oid.StartsWith(root + ".", StringComparison.Ordinal)) return cells;
                            if (cells.Count == 128 || !SnmpHardwarePlan.ValidOid(oid) || SnmpBrowse.Compare(cursor, oid) >= 0)
                            {
                                truncated = true;
                                cells.Clear();
                                return cells;
                            }
                            cells[oid[(root.Length + 1)..]] = field.Data;
                            cursor = oid;
                        }
                    }
                }
                catch (Exception) { /* Optional table unavailable. */ }
                cells.Clear();
                return cells;
            }
            foreach (var m in plan.Metrics.Where(m => m.Source == MetricSource.Column))
            {
                var column = await Column(m.Oid);
                if (column.Count == 0) continue;
                if (readings.Count >= 256) { truncated = true; break; }
                if (m.Aggregate)
                {
                    var numbers = column.Values.Select(Number).OfType<double>().ToArray();
                    if (numbers.Length > 0)
                        readings.Add(new(m.Key, m.Calculation switch {
                            MetricCalculation.Maximum => numbers.Max(), MetricCalculation.Minimum => numbers.Min(), _ => numbers.Average() }));
                    continue;
                }
                var capacities = await Column(m.CapacityOid);
                var labels = await Column(m.LabelOid);
                foreach (var (index, cell) in column)
                {
                    if (readings.Count >= 256) { truncated = true; break; }
                    if (Number(cell) is not double value) continue;
                    var label = labels.GetValueOrDefault(index) is OctetString text
                        ? new string(text.ToString(System.Text.Encoding.UTF8).Where(c => !char.IsControl(c)).Take(80).ToArray()).Trim() : "";
                    readings.Add(new(m.Key, value, Number(capacities.GetValueOrDefault(index)), index, label.Length > 0 ? label : null));
                }
            }
        }

        bool netCpu = false, netMemory = false;
        try
        {
            await Fetch(plan.CpuOid, plan.MemoryOid, plan.FreeOid, plan.TemperatureOid);
            var values = scalars;
            cpu = values.GetValueOrDefault(plan.CpuOid ?? "");
            if (plan.CpuIdle) cpu = 100 - cpu;
            memory = SnmpHardwarePlan.MemoryPercent(plan.Calculation, values.GetValueOrDefault(plan.MemoryOid ?? ""),
                values.GetValueOrDefault(plan.FreeOid ?? ""));
            temperature = values.GetValueOrDefault(plan.TemperatureOid ?? "") * plan.TemperatureFactor;
            if (plan.HostResources && string.IsNullOrEmpty(plan.CpuOid))
                cpu = (await Rows(mib + "25.3.3.1.2")).Select(r => Number(r.Cells[0])).Where(n => n is >= 0 and <= 100).Average();
            if (plan.HostResources && string.IsNullOrEmpty(plan.MemoryOid))
            {
                const string storage = mib + "25.2.3.1.";
                double total = 0, used = 0;
                foreach (var (_, c) in await Rows(storage + "2", storage + "4", storage + "5", storage + "6"))
                    if (c[0] is ObjectIdentifier type && type.ToString() == mib + "25.2.1.2" &&
                        Number(c[1]) is double units && units > 0 && Number(c[2]) is double size && size > 0 &&
                        Number(c[3]) is double busy && busy >= 0 && busy <= size)
                    {
                        total += units * size;
                        used += units * busy;
                    }
                if (total > 0) memory = used * 100 / total;
            }
            // One extra GET at most. Explicit OIDs and zero readings take precedence.
            var needCpu = plan.HostResources && cpu == null && string.IsNullOrEmpty(plan.CpuOid);
            var needRam = plan.HostResources && memory == null && string.IsNullOrEmpty(plan.MemoryOid);
            if (needCpu || needRam)
            {
                await Fetch(needCpu ? SnmpHardwarePlan.Idle : null,
                    needRam ? SnmpHardwarePlan.FreeRam : null, needRam ? SnmpHardwarePlan.TotalRam : null);
                var extra = scalars;
                if (needCpu && extra.GetValueOrDefault(SnmpHardwarePlan.Idle) is double idle and >= 0 and <= 100)
                {
                    cpu = 100 - idle;
                    netCpu = true;
                }
                if (needRam)
                {
                    memory = SnmpHardwarePlan.MemoryPercent(MemoryFormula.FreeTotal,
                        extra.GetValueOrDefault(SnmpHardwarePlan.FreeRam), extra.GetValueOrDefault(SnmpHardwarePlan.TotalRam));
                    netMemory = memory.HasValue;
                }
            }
            if (plan.Sensors && string.IsNullOrEmpty(plan.TemperatureOid))
            {
                if (plan.Cisco)
                {
                    const string env = cisco + "13.1.3.1.";
                    foreach (var (_, cells) in await Rows(env + "3", env + "6"))
                        if (Number(cells[1]) is >= 1 and <= 4 && Number(cells[0]) is double value and >= -273.15 and <= 1000 &&
                            (temperature == null || value > temperature)) temperature = value;
                    if (temperature == null) await ReadSensors(cisco + "91.1.1.1.1.");
                }
                if (temperature == null) await ReadSensors(mib + "99.1.1.1.");
            }
            if (plan.Cisco && interfaces != null)
            {
                // StackWise is indexed by entPhysicalIndex. Join the member number and MAC on that index.
                const string stack = cisco + "500.1.2.1.1.";
                var members = new Dictionary<int, string>();
                var seen = new HashSet<int>();
                foreach (var (_, cells) in await Rows(stack + "1", stack + "7"))
                {
                    if (Number(cells[0]) is not (double number and >= 1 and <= 255) ||
                        cells[1] is not OctetString mac || mac.GetRaw() is not { Length: 6 } bytes ||
                        bytes.All(b => b == 0) || (bytes[0] & 1) != 0) continue;
                    if (!seen.Add((int)number)) members.Remove((int)number);
                    else members[(int)number] = BitConverter.ToString(bytes).Replace('-', ':');
                }
                if (members.Count is > 0 and <= 64) interfaces.MemberMacs = members;
                if (plan.Vlans && string.IsNullOrEmpty(plan.VlanColumn))
                {
                    // Both Cisco tables use ifIndex. Native VLAN is meaningful only on an active trunk.
                    const string trunk = cisco + "46.1.6.1.1.";
                    var trunks = (await Rows(trunk + "14", trunk + "5")).Where(r => Number(r.Cells[0]) == 1)
                        .ToDictionary(r => r.Index, r => Number(r.Cells[1]));
                    var access = (await Rows(cisco + "68.1.2.2.1.2")).ToDictionary(r => r.Index, r => Number(r.Cells[0]));
                    for (var i = 0; i < interfaces.Rows.Length; i++)
                    {
                        var row = interfaces.Rows[i];
                        var isTrunk = trunks.TryGetValue(row.Index, out var native);
                        var vlan = isTrunk ? native : access.GetValueOrDefault(row.Index);
                        if (vlan is >= 1 and <= 4094)
                            interfaces.Rows[i] = row with { Pvid = (int)vlan.Value, Trunk = isTrunk };
                        else if (isTrunk) interfaces.Rows[i] = row with { Trunk = true };
                    }
                }
            }
            if (plan.Power)
            {
                const string pse = mib + "105.1.3.1.1.";
                var groups = await Rows(pse + "2", pse + "4");
                if (groups.Count > 0 && groups.All(r => Number(r.Cells[0]) > 0))
                    budget = groups.Sum(r => Number(r.Cells[0]));
                if (groups.Count > 0 && groups.All(r => Number(r.Cells[1]) >= 0))
                    watts = groups.Sum(r => Number(r.Cells[1]));
            }
            if (interfaces != null && !string.IsNullOrEmpty(plan.VlanColumn) && !plan.BridgeIndexed)
            {
                var byIndex = (await Rows(plan.VlanColumn)).ToDictionary(r => r.Index, r => Number(r.Cells[0]));
                for (var i = 0; i < interfaces.Rows.Length; i++)
                {
                    var row = interfaces.Rows[i];
                    if (byIndex.GetValueOrDefault(row.Index) is double vlan and >= 1 and <= 4094)
                        interfaces.Rows[i] = row with { Pvid = (int)vlan };
                }
            }
            else if (interfaces != null && (plan.Vlans || !string.IsNullOrEmpty(plan.VlanColumn)) &&
                interfaces.Rows.Any(r => r.Pvid == null))
            {
                var bridge = await Rows(mib + "17.1.4.1.2", string.IsNullOrEmpty(plan.VlanColumn) ? mib + "17.7.1.4.5.1.1" : plan.VlanColumn);
                var ports = bridge.Where(r => Number(r.Cells[0]) is > 0 and <= int.MaxValue)
                    .GroupBy(r => (int)Number(r.Cells[0])!.Value).Where(g => g.Count() == 1)
                    .ToDictionary(g => g.Key, g => Number(g.Single().Cells[1]));
                for (var i = 0; i < interfaces.Rows.Length; i++)
                {
                    var row = interfaces.Rows[i];
                    if (row.Pvid == null && ports.GetValueOrDefault(row.Index) is double pvid and >= 1 and <= 4094)
                        interfaces.Rows[i] = row with { Pvid = (int)pvid };
                }
            }
            if (interfaces != null && !string.IsNullOrEmpty(plan.PortPowerColumn))
            {
                var ports = (await Rows(plan.PortPowerColumn)).ToDictionary(r => r.Index, r => Number(r.Cells[0]) * plan.PowerFactor);
                for (var i = 0; i < interfaces.Rows.Length; i++)
                {
                    var row = interfaces.Rows[i];
                    if (ports.GetValueOrDefault(row.Index) is double power and >= 0 and <= 1000)
                        interfaces.Rows[i] = row with { PoeWatts = power };
                }
            }
        }
        catch (Exception) { /* Keep completed readings if the remaining optional queries time out. */ }
        if (!ct.IsCancellationRequested && plan.Metrics.Count > 0)
        {
            try { await ReadMetrics(); }
            catch (Exception) { /* Retain the base inventory and completed measurements. */ }
        }
        var result = new SnmpHardware(cpu is >= 0 and <= 100 ? cpu : null, memory is >= 0 and <= 100 ? memory : null,
            temperature is >= -273.15 and <= 1000 ? temperature : null, watts is >= 0 and <= 10000000 ? watts : null,
            budget is > 0 and <= 10000000 ? budget : null)
            { NetCpu = netCpu, NetMemory = netMemory, CalculationsSupported = true, Truncated = truncated, Readings = readings.ToArray() };
        return result.Valid() ? result : null;
    }
}
