using System;
using System.Threading.Tasks;
using AgileConfig.Server.Common;
using AgileConfig.Server.IService;
using AgileConfig.Server.Snapshot;
using Microsoft.AspNetCore.Http;

namespace AgileConfig.Server.Service;

/// <summary>
///     Authenticates configuration clients against the node's snapshot, so that it works without the database.
/// </summary>
public class AppBasicAuthService : IAppBasicAuthService
{
    private readonly INodeSnapshotStore _snapshotStore;

    public AppBasicAuthService(INodeSnapshotStore snapshotStore)
    {
        _snapshotStore = snapshotStore;
    }

    /// <summary>
    ///     Parse the appId and secret from the HTTP request.
    /// </summary>
    /// <param name="httpRequest">Incoming HTTP request containing the Authorization header.</param>
    /// <returns>Tuple of Application ID and secret extracted from the header.</returns>
    public (string, string) GetAppIdSecret(HttpRequest httpRequest)
    {
        return Encrypt.UnboxBasicAuth(httpRequest);
    }

    public Task<bool> ValidAsync(HttpRequest httpRequest)
    {
        var (appId, secret) = GetAppIdSecret(httpRequest);
        if (string.IsNullOrEmpty(appId)) return Task.FromResult(false);

        // Only enabled applications are part of the snapshot.
        var app = _snapshotStore.GetRequired().GetApp(appId);

        return Task.FromResult(app != null && (app.Secret ?? "") == (secret ?? ""));
    }

    public (string, string) GetUserNamePassword(HttpRequest httpRequest)
    {
        throw new NotImplementedException();
    }
}
