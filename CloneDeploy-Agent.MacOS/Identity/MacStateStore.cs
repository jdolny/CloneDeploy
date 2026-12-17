global using MacConfiguration = CloneDeploy_Agent.UnixConfiguration;
global using MacIdentity = CloneDeploy_Agent.UnixIdentity;
global using MacIdentityState = CloneDeploy_Agent.UnixIdentityState;

namespace CloneDeploy_Agent.MacOS;

public sealed class MacStateStore(string directory, bool readOnly = false) : UnixStateStore(directory, readOnly)
{
    public const string DefaultDirectory = "/Library/Application Support/CloneDeploy/Agent";
}
