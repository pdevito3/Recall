namespace Recall.UnitTests.Resources.Extensions;

using Microsoft.AspNetCore.HttpOverrides;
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
}
