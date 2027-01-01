using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading.Tasks;
using AgileConfig.Server.Application.Users;
using AgileConfig.Server.Common;
using AgileConfig.Server.IService;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace ApiSiteTests;

[TestClass]
[DoNotParallelize]
public class RecentPublishesIntegrationTests
{
    private const string GrantedApp = "recent-granted";
    private const string ForeignApp = "recent-foreign";

    [TestMethod]
    public async Task RecentPublishes_ListNewestFirstAcrossEnvironments_OnlyForAccessibleApps()
    {
        using var host = new V2ApiSiteTestHost();
        foreach (var id in new[] { GrantedApp, ForeignApp })
        {
            var createApp = await host.SendAsync(HttpMethod.Post, "/api/v2/applications",
                new { id, name = id + "-name", secret = "secret", enabled = true });
            Assert.AreEqual(HttpStatusCode.Created, createApp.StatusCode);
        }

        // TEST has its own database, DEV shares the default one with the other environments.
        await Publish(host, GrantedApp, "TEST", "granted-1");
        await Task.Delay(1100);
        await Publish(host, ForeignApp, "DEV", "foreign-1");
        await Task.Delay(1100);
        await Publish(host, GrantedApp, "TEST", "granted-2");

        using (var scope = host.Services.CreateScope())
        {
            var created = await scope.ServiceProvider.GetRequiredService<IUserManagementService>()
                .CreateAsync(new CreateUserCommand("operator", "pwd", "team-a", [SystemRoleConstants.OperatorId]));
            Assert.IsTrue(created.Succeeded);
            await scope.ServiceProvider.GetRequiredService<IAppService>()
                .SaveUserAppAuth(GrantedApp, [created.Value.Id]);
        }

        var admin = await Login(host, "admin", "1");
        var all = await RecentPublishes(host, admin, 10);
        CollectionAssert.AreEqual(new[] { "granted-2", "foreign-1", "granted-1" }, Logs(all));
        var newest = all.EnumerateArray().First();
        Assert.AreEqual(GrantedApp, newest.GetProperty("appId").GetString());
        Assert.AreEqual(GrantedApp + "-name", newest.GetProperty("appName").GetString());
        Assert.AreEqual("TEST", newest.GetProperty("env").GetString());
        Assert.AreEqual(2, newest.GetProperty("version").GetInt32());
        Assert.AreEqual("admin", newest.GetProperty("publishUserName").GetString());
        Assert.AreEqual("DEV", all.EnumerateArray().ElementAt(1).GetProperty("env").GetString());

        CollectionAssert.AreEqual(new[] { "granted-2", "foreign-1" }, Logs(await RecentPublishes(host, admin, 2)));

        var operatorToken = await Login(host, "operator", "pwd");
        CollectionAssert.AreEqual(new[] { "granted-2", "granted-1" },
            Logs(await RecentPublishes(host, operatorToken, 10)));
    }

    private static async Task Publish(V2ApiSiteTestHost host, string appId, string env, string log)
    {
        var createConfig = await host.SendAsync(HttpMethod.Post,
            $"/api/v2/applications/{appId}/environments/{env}/configurations",
            new { key = log, value = log });
        Assert.AreEqual(HttpStatusCode.Created, createConfig.StatusCode);

        var release = await host.SendAsync(HttpMethod.Post,
            $"/api/v2/applications/{appId}/environments/{env}/releases", new { log });
        Assert.AreEqual(HttpStatusCode.Created, release.StatusCode);
    }

    private static async Task<AuthenticationHeaderValue> Login(V2ApiSiteTestHost host, string userName,
        string password)
    {
        var login = await V2ApiSiteTestHost.ReadJsonAsync(await host.SendAsync(HttpMethod.Post, "/admin/jwt/login",
            new { userName, password }));
        return new AuthenticationHeaderValue("Bearer", login.GetProperty("token").GetString());
    }

    private static async Task<JsonElement> RecentPublishes(V2ApiSiteTestHost host,
        AuthenticationHeaderValue authorization, int top)
    {
        var response = await host.SendAsync(HttpMethod.Get, $"/config/recentPublishes?top={top}",
            authorization: authorization);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var json = await V2ApiSiteTestHost.ReadJsonAsync(response);
        Assert.IsTrue(json.GetProperty("success").GetBoolean());
        return json.GetProperty("data");
    }

    private static string[] Logs(JsonElement data)
    {
        return data.EnumerateArray().Select(x => x.GetProperty("log").GetString()).ToArray();
    }
}
