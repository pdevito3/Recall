namespace Recall.UnitTests.Resources.Extensions;

using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Recall.ArchitectureFixtures;
using Recall.Server.Resources.Extensions;
using Shouldly;

public class ForwardedForReadTests
{
    [Test]
    public void no_server_code_but_the_host_wiring_names_the_forwarded_for_header()
    {
        // Act & Assert
        ForwardedForReads(typeof(HostExtensions).Assembly).ShouldBe(["Recall.Server.Resources.Extensions.HostExtensions"],
            "A client can write X-Forwarded-For, so a limit or a log that reads it counts the address that the client "
            + "picks (ADR 0024). Read http.Connection.RemoteIpAddress, which the forwarded headers middleware of "
            + "HostExtensions sets only from a proxy in TrustedProxies, and for a bucket use ConnectionAddress.BucketOf.");
    }

    [Test]
    public void the_rule_finds_each_way_to_read_the_header()
    {
        // Act & Assert
        ForwardedForReads(typeof(FixtureMarker).Assembly).ShouldBe(
        [
            "Recall.ArchitectureFixtures.Resources.Entrypoints.ForwardedHeaderReads.ReadsTheHeaderByName",
            "Recall.ArchitectureFixtures.Resources.Entrypoints.ForwardedHeaderReads.ReadsTheHeaderName",
        ]);
    }

    private static string[] ForwardedForReads(Assembly assembly)
    {
        var module = ModuleDefinition.ReadModule(new MemoryStream(File.ReadAllBytes(assembly.Location)));
        return module.GetTypes()
            .Where(type => type.Methods.Any(m => m.HasBody && m.Body.Instructions.Any(ReadsForwardedFor)))
            .Select(type => Outermost(type).FullName)
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToArray();
    }

    private static bool ReadsForwardedFor(Instruction instruction) => instruction.Operand switch
    {
        string text => text.Equals("X-Forwarded-For", StringComparison.OrdinalIgnoreCase),
        MethodReference method => method.Name == "get_XForwardedForHeaderName",
        _ => false,
    };

    private static TypeDefinition Outermost(TypeDefinition type)
    {
        while (type.DeclaringType is not null)
            type = type.DeclaringType;
        return type;
    }
}
