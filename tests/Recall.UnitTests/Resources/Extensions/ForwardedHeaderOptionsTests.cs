namespace Recall.UnitTests.Resources.Extensions;

using System.Reflection;
using Microsoft.AspNetCore.HttpOverrides;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Recall.ArchitectureFixtures;
using Recall.Server.Resources.Extensions;
using Shouldly;

public class ForwardedHeaderOptionsTests
{
    [Test]
    public void the_server_reads_no_client_address_from_a_proxy_header()
    {
        // Arrange
        var options = HostExtensions.ForwardedHeaderOptions();

        // Act
        var readsForwardedFor = options.ForwardedHeaders.HasFlag(ForwardedHeaders.XForwardedFor);

        // Assert
        readsForwardedFor.ShouldBeFalse("A client can write X-Forwarded-For, so it could pick the address that the "
            + "limits of login starts and password tries count (ADR 0024). Read only XForwardedProto in "
            + "HostExtensions.ForwardedHeaderOptions.");
    }

    [Test]
    public void no_server_code_reads_the_forwarded_for_header()
    {
        // Act & Assert
        ForwardedForReads(typeof(HostExtensions).Assembly).ShouldBeEmpty(
            "A client can write X-Forwarded-For, so a limit or a log that reads it counts the address that the client "
            + "picks (ADR 0024). Read http.Connection.RemoteIpAddress, and for a bucket use ConnectionAddress.BucketOf.");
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
