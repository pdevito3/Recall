namespace Recall.FunctionalTests.Auth;

using System.Net;
using Recall.Server.Auth;
using Shouldly;

public class HostLimitTests
{
    private const int MostStartsInTwoWindows = 40;

    [Test]
    public async Task with_allowed_hosts_set_a_forged_host_is_refused_before_a_login_starts()
    {
        // Arrange
        using var client = AuthHosts.Limited.NewClient();
        using var forged = new HttpRequestMessage(HttpMethod.Get, "/auth/status");
        forged.Headers.Host = "evil.test";

        // Act
        var refused = await client.SendAsync(forged);
        var allowed = await client.GetAsync("/auth/status");

        // Assert
        refused.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        allowed.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Test]
    public async Task many_login_starts_at_one_time_meet_the_limit()
    {
        // Arrange
        using var client = AuthHosts.Limited.NewClient();

        // Act
        var answers = await Task.WhenAll(Enumerable.Range(0, 45).Select(_ => client.GetAsync("/auth/oidc/stub/start?client=web")));

        // Assert
        var codes = answers.Select(answer => answer.StatusCode).ToList();
        codes.ShouldContain(HttpStatusCode.TooManyRequests);
        codes.ShouldContain(HttpStatusCode.Redirect);
        codes.Count(code => code == HttpStatusCode.Redirect).ShouldBeLessThanOrEqualTo(MostStartsInTwoWindows);
    }

    [Test]
    public async Task one_flooding_address_leaves_another_address_able_to_start()
    {
        // Arrange
        using var client = AuthHosts.Limited.NewClient();

        // Act
        var flood = await Task.WhenAll(Enumerable.Range(0, 45).Select(_ => client.SendAsync(StartFrom("203.0.113.10"))));
        var other = await client.SendAsync(StartFrom("203.0.113.11"));

        // Assert
        flood.Select(answer => answer.StatusCode).ShouldContain(HttpStatusCode.TooManyRequests);
        other.StatusCode.ShouldBe(HttpStatusCode.Redirect);
    }

    [Test]
    public async Task a_new_forwarded_header_on_each_request_gets_no_new_bucket()
    {
        // Arrange
        using var client = AuthHosts.Limited.NewClient();

        // Act
        var answers = await Task.WhenAll(Enumerable.Range(0, 45).Select(index =>
        {
            var request = StartFrom("203.0.113.20");
            request.Headers.Add("X-Forwarded-For", $"198.51.100.{index}");
            return client.SendAsync(request);
        }));

        // Assert
        answers.Count(answer => answer.StatusCode == HttpStatusCode.Redirect).ShouldBeLessThanOrEqualTo(MostStartsInTwoWindows);
    }

    [Test]
    [Arguments("192.0.2.1", "192.0.2.1")]
    [Arguments("::ffff:192.0.2.1", "192.0.2.1")]
    [Arguments("2001:db8:1:2:3:4:5:6", "2001:db8:1:2::")]
    [Arguments("2001:db8:1:2:ffff:ffff:ffff:ffff", "2001:db8:1:2::")]
    [Arguments("fd7a:115c:a1e0::5b01:2c3d", "fd7a:115c:a1e0::5b01:2c3d")]
    [Arguments("fd7a:115c:a1e1::5b01:2c3d", "fd7a:115c:a1e1::")]
    public void a_bucket_is_one_ipv4_address_or_one_ipv6_network(string address, string bucket)
    {
        // Act
        var actual = ConnectionAddress.BucketOf(IPAddress.Parse(address));

        // Assert
        actual.ShouldBe(bucket);
    }

    [Test]
    public void two_tailnet_devices_in_one_64_get_two_buckets_and_two_other_ipv6_addresses_in_one_64_share_one()
    {
        // Act
        var firstDevice = ConnectionAddress.BucketOf(IPAddress.Parse("fd7a:115c:a1e0::5b01:2c3d"));
        var secondDevice = ConnectionAddress.BucketOf(IPAddress.Parse("fd7a:115c:a1e0::7e02:4d5e"));
        var firstOther = ConnectionAddress.BucketOf(IPAddress.Parse("2001:db8:1:2::5b01:2c3d"));
        var secondOther = ConnectionAddress.BucketOf(IPAddress.Parse("2001:db8:1:2::7e02:4d5e"));

        // Assert
        firstDevice.ShouldNotBe(secondDevice);
        firstOther.ShouldBe(secondOther);
    }

    [Test]
    public async Task a_refused_start_is_a_page_that_says_when_to_try_again()
    {
        // Arrange
        using var client = AuthHosts.Limited.NewClient();

        // Act
        var answers = await Task.WhenAll(Enumerable.Range(0, 45).Select(_ => client.SendAsync(StartFrom("203.0.113.30"))));

        // Assert
        var refused = answers.First(answer => answer.StatusCode == HttpStatusCode.TooManyRequests);
        var wait = refused.Headers.RetryAfter!.Delta!.Value.TotalSeconds;
        wait.ShouldBeInRange(1, 10);
        refused.Content.Headers.ContentType!.MediaType.ShouldBe("text/html");
        var page = await refused.Content.ReadAsStringAsync();
        page.ShouldContain("<h1>Too many sign-in attempts</h1>");
        page.ShouldContain(">Try again</a>");
        page.ShouldContain("/auth/oidc/stub/start?client=web&amp;returnUrl=%2Fentries");
    }

    [Test]
    public async Task the_login_page_takes_no_permit_of_a_login_start()
    {
        // Arrange
        using var client = AuthHosts.Limited.NewClient();
        var pages = await Task.WhenAll(Enumerable.Range(0, 15).Select(_ => client.SendAsync(From(HttpMethod.Get, "/auth/login", "203.0.113.40"))));

        // Act
        var starts = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => client.SendAsync(StartFrom("203.0.113.40"))));

        // Assert
        pages.Select(page => page.StatusCode).ShouldAllBe(code => code != HttpStatusCode.TooManyRequests);
        starts.Select(start => start.StatusCode).ShouldAllBe(code => code == HttpStatusCode.Redirect);
    }

    [Test]
    [Property("Rule", "PWD-12")]
    public async Task a_flood_of_password_posts_meets_the_limit_and_links_back_to_the_login_page()
    {
        // Arrange
        using var client = AuthHosts.Limited.NewClient();

        // Act
        var answers = await Task.WhenAll(Enumerable.Range(0, 45).Select(_ =>
        {
            var post = From(HttpMethod.Post, "/auth/password/login", "203.0.113.50");
            post.Content = new FormUrlEncodedContent([KeyValuePair.Create("state", "none"), KeyValuePair.Create("loginName", "ada"), KeyValuePair.Create("password", "a wrong password")]);
            return client.SendAsync(post);
        }));

        // Assert
        var refused = answers.First(answer => answer.StatusCode == HttpStatusCode.TooManyRequests);
        refused.Headers.RetryAfter!.Delta!.Value.TotalSeconds.ShouldBeInRange(1, 10);
        var page = await refused.Content.ReadAsStringAsync();
        page.ShouldContain("<h1>Too many sign-in attempts</h1>");
        page.ShouldContain("href=\"/auth/login\"");
        answers.Count(answer => answer.StatusCode != HttpStatusCode.TooManyRequests).ShouldBeLessThanOrEqualTo(MostStartsInTwoWindows);
    }

    private static HttpRequestMessage From(HttpMethod method, string url, string address)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Add(AuthFlowFactory.ConnectionAddressHeader, address);
        return request;
    }

    private static HttpRequestMessage StartFrom(string address)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/auth/oidc/stub/start?client=web&returnUrl=%2Fentries");
        request.Headers.Add(AuthFlowFactory.ConnectionAddressHeader, address);
        return request;
    }
}
