namespace CloneDeploy_Agent.Contracts;

public sealed record AgentRebootRequest(string BootId, string Operation);
public sealed record AgentRebootDecision(bool Allowed, bool Grouped, string Reason, Guid? ReservationId = null);
