using System.Runtime.CompilerServices;
using SeaPowerKeel.ModManager;
using SeaPowerKeel.Parts;

namespace SeaPowerKeel.Tests.ModManager;

// The mod manager reads change notes and pages through what Keel lends it: here Keel's own host, without a config file.
internal static class PartHostForTests
{
    [ModuleInitializer]
    internal static void Lend() => ModManagerPart.Host = new PartHost(null, null);
}
