using System.Security.AccessControl;

namespace RebootManager.Service.Platform;

/// <summary>Creates the data folders that are missing. A folder that somebody deleted would otherwise come back with the permissions of
/// ProgramData, where every user can create files. The descriptors are the ones that the installer sets (RebootManager.Setup.psm1; a
/// test compares them).</summary>
internal static class DataFolders
{
    /// <summary>Folder of the publisher, shared with other products: below it everything stays as Windows has it in ProgramData, but
    /// users cannot create anything in the folder itself.</summary>
    internal const string VendorSddl = "D:PAI(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICIIO;GA;;;CO)(A;OICI;0x1200a9;;;BU)(A;CIIO;DCLCRPCR;;;BU)";

    /// <summary>SYSTEM and Administrators write; users read the folder itself, but not what is below it.</summary>
    internal const string RootSddl = "D:PAI(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;;0x1200a9;;;BU)";

    /// <summary>Images for the agent, which runs as the user: added to what the root passes on.</summary>
    internal const string ReadableSddl = "D:AI(A;OICI;0x1200a9;;;BU)";

    /// <summary>Only what the root passes on: SYSTEM and Administrators.</summary>
    internal const string PrivateSddl = "D:AI";

    /// <summary>Folders in the order in which they have to be created, with the descriptor of each one.</summary>
    internal static IReadOnlyList<(string Path, string Sddl)> Plan(string root) =>
    [
        (Path.GetDirectoryName(root)!, VendorSddl),
        (root, RootSddl),
        (Path.Combine(root, "Assets"), ReadableSddl),
        (Path.Combine(root, "Cache"), ReadableSddl),
        (Path.Combine(root, "State"), PrivateSddl),
        (Path.Combine(root, "Logs"), PrivateSddl),
        (Path.Combine(root, "Diagnostics"), PrivateSddl),
    ];

    internal static void Create(IEnumerable<(string Path, string Sddl)> plan)
    {
        foreach (var (path, sddl) in plan)
        {
            if (Directory.Exists(path))
            {
                continue;
            }

            var security = new DirectorySecurity();
            security.SetSecurityDescriptorSddlForm(sddl, AccessControlSections.Access);
            if (security.AreAccessRulesProtected)
            {
                Directory.CreateDirectory(path, security); // never open to users, not even for a moment
            }
            else
            {
                // Windows does not merge what the parent passes on into a descriptor given at creation: SYSTEM would have no access.
                Directory.CreateDirectory(path);
                Directory.SetAccessControl(path, security);
            }
        }
    }
}
