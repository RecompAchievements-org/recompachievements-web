using System.Net;
using Microsoft.AspNetCore.Hosting;
using static RecompAchievements.Api.Tests.Accounts.AccountTestKit;

namespace RecompAchievements.Api.Tests.Accounts;

// Site-wide email limit: many visitors (each under their own limit) still can't flood email requests.
public sealed class EmailFloodTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Email_requests_from_many_visitors_beyond_the_site_wide_limit_are_rate_limited()
    {
        using var limited = factory.WithWebHostBuilder(builder => builder.UseSetting("RateLimiting:EmailRequestsPerMinute", "3"));

        var statuses = new List<HttpStatusCode>();
        for (var visitor = 1; visitor <= 4; visitor++)
        {
            using var client = limited.CreateWebsiteClient($"198.51.100.{visitor}");
            using var response = await Post(client, "/api/v1/auth/forgot-password", new { email = NewEmail(), locale = "en" });
            statuses.Add(response.StatusCode);
        }

        Assert.Equal([HttpStatusCode.Accepted, HttpStatusCode.Accepted, HttpStatusCode.Accepted, HttpStatusCode.TooManyRequests], statuses);
    }
}
