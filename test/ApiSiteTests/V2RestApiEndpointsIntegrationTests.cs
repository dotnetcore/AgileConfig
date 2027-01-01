using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using AgileConfig.Server.Apisite.Controllers.api.v2.Models;
using AgileConfig.Server.Data.Entity;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace ApiSiteTests;

[TestClass]
[DoNotParallelize]
public class V2RestApiEndpointsIntegrationTests
{
    [TestMethod]
    public async Task ApplicationsConfigurationsAndReleases_ShouldFollowRestSemantics()
    {
        using var host = new V2ApiSiteTestHost();
        var applicationId = $"v2-{Guid.NewGuid():N}";

        var createApplication = await host.SendAsync(HttpMethod.Post, "/api/v2/applications", new
        {
            id = applicationId,
            name = "V2 integration application",
            group = "integration",
            secret = "client-secret",
            enabled = true,
            isInheritanceSource = false,
            inheritsFrom = Array.Empty<string>()
        });
        Assert.AreEqual(HttpStatusCode.Created, createApplication.StatusCode);
        Assert.AreEqual($"/api/v2/applications/{applicationId}", createApplication.Headers.Location?.PathAndQuery);
        var application = await V2ApiSiteTestHost.ReadJsonAsync(createApplication);
        Assert.AreEqual(applicationId, application.GetProperty("id").GetString());
        Assert.IsFalse(application.TryGetProperty("secret", out _));

        var duplicateApplication = await host.SendAsync(HttpMethod.Post, "/api/v2/applications", new
        {
            id = applicationId,
            name = "Duplicate"
        });
        await AssertProblem(duplicateApplication, HttpStatusCode.Conflict);

        var applicationList = await host.SendAsync(HttpMethod.Get, "/api/v2/applications");
        Assert.AreEqual(HttpStatusCode.OK, applicationList.StatusCode);
        var applications = await V2ApiSiteTestHost.ReadJsonAsync(applicationList);
        Assert.IsTrue(applications.EnumerateArray().Any(x => x.GetProperty("id").GetString() == applicationId));

        var updateApplication = await host.SendAsync(HttpMethod.Put, $"/api/v2/applications/{applicationId}", new
        {
            name = "V2 integration application updated",
            group = "integration-updated",
            secret = "client-secret",
            enabled = true,
            isInheritanceSource = false,
            inheritsFrom = Array.Empty<string>()
        });
        Assert.AreEqual(HttpStatusCode.OK, updateApplication.StatusCode);
        var updatedApplication = await V2ApiSiteTestHost.ReadJsonAsync(updateApplication);
        Assert.AreEqual("integration-updated", updatedApplication.GetProperty("group").GetString());

        var createConfiguration = await host.SendAsync(HttpMethod.Post,
            $"/api/v2/applications/{applicationId}/environments/TEST/configurations", new
            {
                group = "database",
                key = "connectionString",
                value = "v1",
                description = "first value"
            });
        Assert.AreEqual(HttpStatusCode.Created, createConfiguration.StatusCode);
        var configuration = await V2ApiSiteTestHost.ReadJsonAsync(createConfiguration);
        var configurationId = configuration.GetProperty("id").GetString();
        Assert.IsFalse(string.IsNullOrWhiteSpace(configurationId));
        StringAssert.Contains(createConfiguration.Headers.Location?.OriginalString, $"/configurations/{configurationId}");

        var duplicateConfiguration = await host.SendAsync(HttpMethod.Post,
            $"/api/v2/applications/{applicationId}/environments/TEST/configurations", new
            {
                group = "database",
                key = "connectionString",
                value = "duplicate"
            });
        await AssertProblem(duplicateConfiguration, HttpStatusCode.Conflict);

        var firstRelease = await host.SendAsync(HttpMethod.Post,
            $"/api/v2/applications/{applicationId}/environments/TEST/releases", new
            {
                log = "first release"
            });
        Assert.AreEqual(HttpStatusCode.Created, firstRelease.StatusCode);
        var firstReleaseJson = await V2ApiSiteTestHost.ReadJsonAsync(firstRelease);
        var firstReleaseId = firstReleaseJson.GetProperty("id").GetString();
        Assert.AreEqual(1, firstReleaseJson.GetProperty("version").GetInt32());

        var updateConfiguration = await host.SendAsync(HttpMethod.Put,
            $"/api/v2/applications/{applicationId}/environments/TEST/configurations/{configurationId}", new
            {
                group = "database",
                key = "connectionString",
                value = "v2",
                description = "second value"
            });
        Assert.AreEqual(HttpStatusCode.OK, updateConfiguration.StatusCode);
        var updatedConfiguration = await V2ApiSiteTestHost.ReadJsonAsync(updateConfiguration);
        Assert.AreEqual("v2", updatedConfiguration.GetProperty("value").GetString());
        Assert.AreEqual("second value", updatedConfiguration.GetProperty("description").GetString());

        var secondRelease = await host.SendAsync(HttpMethod.Post,
            $"/api/v2/applications/{applicationId}/environments/TEST/releases", new
            {
                log = "second release",
                configurationIds = new[] { configurationId }
            });
        Assert.AreEqual(HttpStatusCode.Created, secondRelease.StatusCode);

        var releasesResponse = await host.SendAsync(HttpMethod.Get,
            $"/api/v2/applications/{applicationId}/environments/TEST/releases");
        Assert.AreEqual(HttpStatusCode.OK, releasesResponse.StatusCode);
        var releases = await V2ApiSiteTestHost.ReadJsonAsync(releasesResponse);
        Assert.IsTrue(releases.GetArrayLength() >= 2);

        var releaseResponse = await host.SendAsync(HttpMethod.Get,
            $"/api/v2/applications/{applicationId}/environments/TEST/releases/{firstReleaseId}");
        Assert.AreEqual(HttpStatusCode.OK, releaseResponse.StatusCode);

        var rollback = await host.SendAsync(HttpMethod.Post,
            $"/api/v2/applications/{applicationId}/environments/TEST/releases/rollbacks", new
            {
                releaseId = firstReleaseId
            });
        Assert.AreEqual(HttpStatusCode.NoContent, rollback.StatusCode);

        var deleteConfiguration = await host.SendAsync(HttpMethod.Delete,
            $"/api/v2/applications/{applicationId}/environments/TEST/configurations/{configurationId}");
        Assert.AreEqual(HttpStatusCode.NoContent, deleteConfiguration.StatusCode);

        var missingConfiguration = await host.SendAsync(HttpMethod.Get,
            $"/api/v2/applications/{applicationId}/environments/TEST/configurations/{configurationId}");
        Assert.AreEqual(HttpStatusCode.NotFound, missingConfiguration.StatusCode);

        var deleteApplication = await host.SendAsync(HttpMethod.Delete, $"/api/v2/applications/{applicationId}");
        Assert.AreEqual(HttpStatusCode.NoContent, deleteApplication.StatusCode);

        var missingApplication = await host.SendAsync(HttpMethod.Get, $"/api/v2/applications/{applicationId}");
        Assert.AreEqual(HttpStatusCode.NotFound, missingApplication.StatusCode);

        var legacyApi = await host.SendAsync(HttpMethod.Get, "/api/app");
        Assert.AreEqual(HttpStatusCode.OK, legacyApi.StatusCode,
            "The legacy REST API must remain available after adding v2 routes.");
    }

    [TestMethod]
    public async Task PublishedConfigurations_ShouldUseApplicationAuthenticationAndEtags()
    {
        using var host = new V2ApiSiteTestHost();
        var applicationId = $"p-{Guid.NewGuid():N}";
        await CreateApplicationAndPublishedConfiguration(host, applicationId, "pull-secret");

        var applicationAuth = V2ApiSiteTestHost.BasicAuthentication(applicationId, "pull-secret");
        var response = await host.SendAsync(HttpMethod.Get,
            $"/api/v2/applications/{applicationId}/environments/TEST/published-configurations",
            authorization: applicationAuth);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.IsTrue(response.Headers.ETag != null);
        Assert.IsTrue(response.Headers.Contains("X-Publish-Timeline-Id"));
        var configurations = await V2ApiSiteTestHost.ReadJsonAsync(response);
        Assert.AreEqual(1, configurations.GetArrayLength());
        Assert.AreEqual("published-value", configurations[0].GetProperty("value").GetString());
        Assert.AreEqual(applicationId, configurations[0].GetProperty("applicationId").GetString());
        Assert.AreEqual("TEST", configurations[0].GetProperty("environment").GetString());

        var notModified = await host.SendAsync(HttpMethod.Get,
            $"/api/v2/applications/{applicationId}/environments/TEST/published-configurations",
            authorization: applicationAuth,
            etag: response.Headers.ETag.Tag);
        Assert.AreEqual(HttpStatusCode.NotModified, notModified.StatusCode);

        var matchingList = await host.SendAsync(HttpMethod.Get,
            $"/api/v2/applications/{applicationId}/environments/TEST/published-configurations",
            authorization: applicationAuth,
            etag: $"\"stale\", W/{response.Headers.ETag.Tag}");
        Assert.AreEqual(HttpStatusCode.NotModified, matchingList.StatusCode);

        var wildcard = await host.SendAsync(HttpMethod.Get,
            $"/api/v2/applications/{applicationId}/environments/TEST/published-configurations",
            authorization: applicationAuth,
            etag: "*");
        Assert.AreEqual(HttpStatusCode.NotModified, wildcard.StatusCode);

        var mismatch = await host.SendAsync(HttpMethod.Get,
            $"/api/v2/applications/another-app/environments/TEST/published-configurations",
            authorization: applicationAuth);
        await AssertProblem(mismatch, HttpStatusCode.BadRequest);
    }

    [TestMethod]
    public async Task Nodes_ShouldBeReadOnlyAndIncludeTheManagementNode()
    {
        using var host = new V2ApiSiteTestHost();

        var list = await host.SendAsync(HttpMethod.Get, "/api/v2/nodes");
        Assert.AreEqual(HttpStatusCode.OK, list.StatusCode);
        var nodes = await V2ApiSiteTestHost.ReadJsonAsync(list);
        Assert.AreEqual(1, nodes.GetArrayLength());
        var node = nodes[0];
        Assert.AreEqual("management", node.GetProperty("role").GetString());
        Assert.IsTrue(node.GetProperty("online").GetBoolean());
        var nodeId = node.GetProperty("id").GetString();
        Assert.IsFalse(string.IsNullOrWhiteSpace(nodeId));

        var get = await host.SendAsync(HttpMethod.Get, $"/api/v2/nodes/{nodeId}");
        Assert.AreEqual(HttpStatusCode.OK, get.StatusCode);
        Assert.AreEqual(nodeId, (await V2ApiSiteTestHost.ReadJsonAsync(get)).GetProperty("id").GetString());

        var missing = await host.SendAsync(HttpMethod.Get, "/api/v2/nodes/missing-node");
        Assert.AreEqual(HttpStatusCode.NotFound, missing.StatusCode);

        var create = await host.SendAsync(HttpMethod.Post, "/api/v2/nodes", new { address = "http://127.0.0.1:1" });
        Assert.AreEqual(HttpStatusCode.MethodNotAllowed, create.StatusCode);
        var delete = await host.SendAsync(HttpMethod.Delete, $"/api/v2/nodes/{nodeId}");
        Assert.AreEqual(HttpStatusCode.MethodNotAllowed, delete.StatusCode);
    }
    [TestMethod]
    public async Task ServiceInstances_ShouldSupportRegistrationHeartbeatFilteringAndDeletion()
    {
        using var host = new V2ApiSiteTestHost();
        var applicationId = $"s-{Guid.NewGuid():N}";
        await CreateApplicationAndPublishedConfiguration(host, applicationId, "registry-secret");
        var applicationAuth = V2ApiSiteTestHost.BasicAuthentication(applicationId, "registry-secret");
        var serviceId = $"service-{Guid.NewGuid():N}";
        // The body the client SDK posts to the 1.x API: its ServiceRegisterInfo serialized with the
        // System.Text.Json defaults, including the properties the server does not use.
        var request = new
        {
            ServiceId = serviceId,
            ServiceName = "V2 service",
            Ip = "127.0.0.1",
            Port = 8080,
            MetaData = new[] { "zone=local" },
            Status = 0,
            CheckUrl = "http://127.0.0.1:8080/health",
            AlarmUrl = "",
            HeartBeatMode = "client",
            Interval = 30,
            ReregisterInterval = 5
        };

        var oversizedMetadata = await host.SendAsync(HttpMethod.Post, "/api/v2/service-instances", new
        {
            serviceId = $"oversized-{Guid.NewGuid():N}",
            serviceName = "V2 service",
            metaData = new[] { new string('x', RegisterServiceInstanceRequest.MetadataMaxLength - 3) }
        }, applicationAuth);
        await AssertProblem(oversizedMetadata, HttpStatusCode.BadRequest);
        // Unlike 1.x, which merged every registration without one into a single instance, serviceId is required.
        var withoutServiceId = await host.SendAsync(HttpMethod.Post, "/api/v2/service-instances",
            new { serviceName = "V2 service", ip = "127.0.0.1" }, applicationAuth);
        await AssertProblem(withoutServiceId, HttpStatusCode.BadRequest);

        var register = await host.SendAsync(HttpMethod.Post, "/api/v2/service-instances", request, applicationAuth);
        Assert.AreEqual(HttpStatusCode.Created, register.StatusCode, await register.Content.ReadAsStringAsync());
        var instance = await V2ApiSiteTestHost.ReadJsonAsync(register);
        var instanceId = instance.GetProperty("id").GetString();
        Assert.IsFalse(string.IsNullOrWhiteSpace(instanceId));
        Assert.AreEqual($"/api/v2/service-instances/{instanceId}", register.Headers.Location?.AbsolutePath);
        Assert.AreEqual(serviceId, instance.GetProperty("serviceId").GetString());
        Assert.AreEqual("V2 service", instance.GetProperty("serviceName").GetString());
        Assert.AreEqual("127.0.0.1", instance.GetProperty("ip").GetString());
        Assert.AreEqual("zone=local", instance.GetProperty("metaData")[0].GetString());
        Assert.AreEqual((int)ServiceStatus.Healthy, instance.GetProperty("status").GetInt32());
        Assert.AreEqual("client", instance.GetProperty("heartBeatMode").GetString());
        Assert.AreEqual("http://127.0.0.1:8080/health", instance.GetProperty("checkUrl").GetString());

        var get = await host.SendAsync(HttpMethod.Get, $"/api/v2/service-instances/{instanceId}",
            authorization: applicationAuth);
        Assert.AreEqual(HttpStatusCode.OK, get.StatusCode);

        // The list entries have the fields of a 1.x list entry plus the id, and an ETag for conditional reads.
        var list = await host.SendAsync(HttpMethod.Get, "/api/v2/service-instances", authorization: applicationAuth);
        Assert.AreEqual(HttpStatusCode.OK, list.StatusCode);
        var etag = list.Headers.ETag?.Tag;
        Assert.IsFalse(string.IsNullOrEmpty(etag));
        var entry = (await V2ApiSiteTestHost.ReadJsonAsync(list)).EnumerateArray()
            .Single(x => x.GetProperty("id").GetString() == instanceId);
        CollectionAssert.AreEquivalent(
            new[] { "id", "serviceId", "serviceName", "ip", "port", "metaData", "status" },
            entry.EnumerateObject().Select(x => x.Name).ToArray());
        using (var notModified = new HttpRequestMessage(HttpMethod.Get, "/api/v2/service-instances"))
        {
            notModified.Headers.Authorization = applicationAuth;
            notModified.Headers.IfNoneMatch.Add(new EntityTagHeaderValue(etag));
            using var response = await host.Client.SendAsync(notModified);
            Assert.AreEqual(HttpStatusCode.NotModified, response.StatusCode);
        }

        var healthy = await host.SendAsync(HttpMethod.Get, "/api/v2/service-instances?status=healthy",
            authorization: applicationAuth);
        Assert.AreEqual(HttpStatusCode.OK, healthy.StatusCode);
        Assert.IsTrue((await V2ApiSiteTestHost.ReadJsonAsync(healthy)).EnumerateArray()
            .Any(x => x.GetProperty("id").GetString() == instanceId));
        var unhealthy = await host.SendAsync(HttpMethod.Get, "/api/v2/service-instances?status=Unhealthy",
            authorization: applicationAuth);
        Assert.AreEqual(0, (await V2ApiSiteTestHost.ReadJsonAsync(unhealthy)).GetArrayLength());
        await AssertProblem(await host.SendAsync(HttpMethod.Get, "/api/v2/service-instances?status=sleeping",
            authorization: applicationAuth), HttpStatusCode.BadRequest);

        // The heartbeat reply carries the same service list version as a 1.x heartbeat reply, which the SDK
        // compares with the MD5 of the list it fetched.
        var heartbeat = await host.SendAsync(HttpMethod.Put,
            $"/api/v2/service-instances/{instanceId}/heartbeat", authorization: applicationAuth);
        Assert.AreEqual(HttpStatusCode.OK, heartbeat.StatusCode);
        var heartbeatJson = await V2ApiSiteTestHost.ReadJsonAsync(heartbeat);
        Assert.AreEqual(instanceId, heartbeatJson.GetProperty("id").GetString());
        var v1Heartbeat = await host.SendAsync(HttpMethod.Post, "/api/registercenter/heartbeat",
            new { uniqueId = instanceId }, applicationAuth);
        Assert.AreEqual((await V2ApiSiteTestHost.ReadJsonAsync(v1Heartbeat)).GetProperty("data").GetString(),
            heartbeatJson.GetProperty("servicesVersion").GetString());

        var updateRegistration =
            await host.SendAsync(HttpMethod.Post, "/api/v2/service-instances", request, applicationAuth);
        Assert.AreEqual(HttpStatusCode.OK, updateRegistration.StatusCode);
        var updatedInstance = await V2ApiSiteTestHost.ReadJsonAsync(updateRegistration);
        Assert.AreEqual(instanceId, updatedInstance.GetProperty("id").GetString());

        var delete = await host.SendAsync(HttpMethod.Delete, $"/api/v2/service-instances/{instanceId}",
            authorization: applicationAuth);
        Assert.AreEqual(HttpStatusCode.NoContent, delete.StatusCode);

        var missing = await host.SendAsync(HttpMethod.Put,
            $"/api/v2/service-instances/{instanceId}/heartbeat", authorization: applicationAuth);
        Assert.AreEqual(HttpStatusCode.NotFound, missing.StatusCode);
        var deleteAgain = await host.SendAsync(HttpMethod.Delete, $"/api/v2/service-instances/{instanceId}",
            authorization: applicationAuth);
        Assert.AreEqual(HttpStatusCode.NotFound, deleteAgain.StatusCode);
    }

    [TestMethod]
    public async Task ServiceInstanceRegistration_ShouldRequireApplicationAuthentication()
    {
        using var host = new V2ApiSiteTestHost();
        var applicationId = $"s-{Guid.NewGuid():N}";
        await CreateApplicationAndPublishedConfiguration(host, applicationId, "registry-secret");
        var request = new
        {
            serviceId = $"service-{Guid.NewGuid():N}",
            serviceName = "V2 service",
            ip = "127.0.0.1",
            port = 8080,
            heartBeatMode = "client"
        };
        var register = await host.SendAsync(HttpMethod.Post, "/api/v2/service-instances", request,
            V2ApiSiteTestHost.BasicAuthentication(applicationId, "registry-secret"));
        Assert.AreEqual(HttpStatusCode.Created, register.StatusCode);
        var instanceId = (await V2ApiSiteTestHost.ReadJsonAsync(register)).GetProperty("id").GetString();

        // Without credentials of an application, including administrator credentials, every registration
        // endpoint is rejected before the request is handled.
        using var client = host.Server.CreateClient();
        foreach (var (credentials, authorization) in new[]
                 {
                     ("none", (AuthenticationHeaderValue)null),
                     ("administrator", V2ApiSiteTestHost.BasicAuthentication("admin", "1")),
                     ("wrong secret", V2ApiSiteTestHost.BasicAuthentication(applicationId, "wrong"))
                 })
        foreach (var (method, path, body) in new (HttpMethod, string, object)[]
                 {
                     (HttpMethod.Get, "/api/v2/service-instances", null),
                     (HttpMethod.Get, $"/api/v2/service-instances/{instanceId}", null),
                     (HttpMethod.Post, "/api/v2/service-instances", request),
                     (HttpMethod.Put, $"/api/v2/service-instances/{instanceId}/heartbeat", null),
                     (HttpMethod.Delete, $"/api/v2/service-instances/{instanceId}", null)
                 })
        {
            using var message = new HttpRequestMessage(method, path);
            message.Headers.Authorization = authorization;
            if (body != null) message.Content = JsonContent.Create(body);
            using var response = await client.SendAsync(message);
            Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode, $"{method} {path}, {credentials}");
        }

        using var v2List = await host.SendAsync(HttpMethod.Get, "/api/v2/service-instances", authorization:
            V2ApiSiteTestHost.BasicAuthentication(applicationId, "registry-secret"));
        Assert.AreEqual(HttpStatusCode.OK, v2List.StatusCode);
        using var v2ById = await host.SendAsync(HttpMethod.Get, $"/api/v2/service-instances/{instanceId}",
            authorization: V2ApiSiteTestHost.BasicAuthentication(applicationId, "registry-secret"));
        Assert.AreEqual(HttpStatusCode.OK, v2ById.StatusCode);

        using var adminList = await host.SendAsync(HttpMethod.Get, "/api/v2/service-instances",
            authorization: V2ApiSiteTestHost.BasicAuthentication("admin", "1"));
        Assert.AreEqual(HttpStatusCode.Forbidden, adminList.StatusCode);
        using var adminById = await host.SendAsync(HttpMethod.Get, $"/api/v2/service-instances/{instanceId}",
            authorization: V2ApiSiteTestHost.BasicAuthentication("admin", "1"));
        Assert.AreEqual(HttpStatusCode.Forbidden, adminById.StatusCode);

        var stillRegistered = await host.SendAsync(HttpMethod.Get, $"/api/v2/service-instances/{instanceId}",
            authorization: V2ApiSiteTestHost.BasicAuthentication(applicationId, "registry-secret"));
        Assert.AreEqual(HttpStatusCode.OK, stillRegistered.StatusCode);
    }

    [TestMethod]
    public async Task V2AdminEndpoints_ShouldRejectInvalidCredentialsAndInvalidModels()
    {
        using var host = new V2ApiSiteTestHost();

        var invalidCredentials = await host.SendAsync(HttpMethod.Get, "/api/v2/applications",
            authorization: V2ApiSiteTestHost.BasicAuthentication("admin", "wrong"));
        Assert.AreEqual(HttpStatusCode.Forbidden, invalidCredentials.StatusCode);

        var invalidModel = await host.SendAsync(HttpMethod.Post, "/api/v2/applications", new
        {
            name = "Missing identifier"
        });
        await AssertProblem(invalidModel, HttpStatusCode.BadRequest);

        var invalidInheritance = await host.SendAsync(HttpMethod.Post, "/api/v2/applications", new
        {
            id = $"child-{Guid.NewGuid():N}",
            name = "Invalid inheritance application",
            inheritsFrom = new[] { "missing-inheritance-source" }
        });
        await AssertProblem(invalidInheritance, HttpStatusCode.BadRequest);

        var missing = await host.SendAsync(HttpMethod.Get, "/api/v2/applications/does-not-exist");
        Assert.AreEqual(HttpStatusCode.NotFound, missing.StatusCode);

        var unknownEnvironment = await host.SendAsync(HttpMethod.Get,
            "/api/v2/applications/does-not-exist/environments/UNKNOWN/configurations");
        await AssertProblem(unknownEnvironment, HttpStatusCode.BadRequest);
    }

    private static async Task CreateApplicationAndPublishedConfiguration(
        V2ApiSiteTestHost host,
        string applicationId,
        string secret)
    {
        var application = await host.SendAsync(HttpMethod.Post, "/api/v2/applications", new
        {
            id = applicationId,
            name = "Published config application",
            secret,
            enabled = true
        });
        Assert.AreEqual(HttpStatusCode.Created, application.StatusCode);

        var configuration = await host.SendAsync(HttpMethod.Post,
            $"/api/v2/applications/{applicationId}/environments/TEST/configurations", new
            {
                key = "published-key",
                value = "published-value"
            });
        Assert.AreEqual(HttpStatusCode.Created, configuration.StatusCode);

        var release = await host.SendAsync(HttpMethod.Post,
            $"/api/v2/applications/{applicationId}/environments/TEST/releases", new { log = "publish" });
        Assert.AreEqual(HttpStatusCode.Created, release.StatusCode);
    }

    private static async Task AssertProblem(HttpResponseMessage response, HttpStatusCode expectedStatus)
    {
        Assert.AreEqual(expectedStatus, response.StatusCode);
        StringAssert.Contains(response.Content.Headers.ContentType?.MediaType, "problem");
        var problem = await V2ApiSiteTestHost.ReadJsonAsync(response);
        Assert.AreEqual((int)expectedStatus, problem.GetProperty("status").GetInt32());
    }
}
