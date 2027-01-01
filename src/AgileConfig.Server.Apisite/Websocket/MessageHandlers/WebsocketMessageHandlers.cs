using System.Collections.Generic;
using AgileConfig.Server.Apisite.NodeSync;
using AgileConfig.Server.IService;
using AgileConfig.Server.Snapshot;

namespace AgileConfig.Server.Apisite.Websocket.MessageHandlers;

public class WebsocketMessageHandlers
{
    public readonly List<IMessageHandler> MessageHandlers;

    public WebsocketMessageHandlers(INodeSnapshotStore snapshotStore, IRegisterCenterService registerCenterService,
        IServiceInfoService serviceInfoService, RegistryForwarder registryForwarder = null)
    {
        MessageHandlers =
        [
            new OldMessageHandler(snapshotStore),
            new MessageHandler(snapshotStore, registerCenterService, serviceInfoService, registryForwarder)
        ];
    }

    /// <summary>
    ///     Configuration version a client compares against: the release id, or the MD5 for clients 1.7.6 and earlier.
    /// </summary>
    internal static string ConfigVersion(INodeSnapshotStore snapshotStore, string appId, string env, bool legacyMd5)
    {
        var snapshot = snapshotStore.GetRequired();
        if (string.IsNullOrEmpty(env)) env = snapshot.Environments.Count > 0 ? snapshot.Environments[0] : env;

        var entry = snapshot.GetEntry(appId, env);
        if (legacyMd5) return entry?.LegacyMd5 ?? NodeSnapshotEntry.ComputeLegacyMd5([]);

        return entry?.PublishTimelineId ?? "";
    }
}
