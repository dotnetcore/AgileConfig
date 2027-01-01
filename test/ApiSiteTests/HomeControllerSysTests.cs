using System.Collections.Generic;
using System.Security.Claims;
using System.Threading.Tasks;
using AgileConfig.Server.Apisite.Controllers;
using AgileConfig.Server.Common;
using AgileConfig.Server.Data.Abstraction.DbProvider;
using AgileConfig.Server.IService;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace ApiSiteTests;

[TestClass]
public sealed class HomeControllerSysTests
{
    [TestMethod]
    public async Task Sys_ForSignedInUser_ReturnsLowercaseDbProvider()
    {
        var controller = CreateController("SQLite", "admin");

        var result = (JsonResult)await controller.Sys();

        Assert.AreEqual("sqlite", Read(result, "dbProvider"));
        Assert.IsNotNull(Read(result, "envList"));
    }

    [TestMethod]
    public async Task Sys_ForAnonymousRequest_DoesNotExposeDbProvider()
    {
        var controller = CreateController("mysql", null);

        var result = (JsonResult)await controller.Sys();

        Assert.IsNull(result.Value.GetType().GetProperty("dbProvider"));
        Assert.IsNull(result.Value.GetType().GetProperty("envList"));
    }

    private static HomeController CreateController(string provider, string userName)
    {
        Global.Config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string> { ["SSO:enabled"] = "false" })
            .Build();

        var settingService = new Mock<ISettingService>();
        settingService.Setup(x => x.GetEnvironmentList()).ReturnsAsync(new[] { "DEV", "PROD" });
        var dbInfo = new Mock<IDbConfigInfo>();
        dbInfo.SetupGet(x => x.Provider).Returns(provider);
        var dbFactory = new Mock<IDbConfigInfoFactory>();
        dbFactory.Setup(x => x.GetConfigInfo(It.IsAny<string>())).Returns(dbInfo.Object);

        var controller = new HomeController(
            settingService.Object,
            new Mock<IUserService>().Object,
            new Mock<IPermissionService>().Object,
            new Mock<ISystemInitializationService>().Object,
            dbFactory.Object);

        var claims = userName == null ? new Claim[0] : new[] { new Claim("username", userName) };
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, userName == null ? null : "test"))
        };
        controller.ControllerContext = new ControllerContext { HttpContext = context };
        return controller;
    }

    private static object Read(JsonResult result, string propertyName)
    {
        var property = result.Value.GetType().GetProperty(propertyName);
        Assert.IsNotNull(property, $"Missing JSON property '{propertyName}'.");
        return property.GetValue(result.Value);
    }
}
