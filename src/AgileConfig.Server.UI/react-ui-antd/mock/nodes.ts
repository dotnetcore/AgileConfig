import { Request, Response } from 'express';
const list = [
    {
        id: "6f1c2a9e0b8d4c3a9f7e5d1b2c3a4f5e",
        role: "management",
        address: null,
        snapshotVersion: "20210218143948-1",
        clientCount: 1,
        connectedAt: null,
        lastHeartbeatAt: null,
        lastReportAt: null,
        online: true
    },
    {
        id: "0d9e8f7a6b5c4d3e2f1a0b9c8d7e6f5a",
        role: "service",
        address: "10.0.0.12",
        snapshotVersion: "20210218143948-1",
        clientCount: 3,
        connectedAt: "2021-02-18T14:30:11.5343426+00:00",
        lastHeartbeatAt: "2021-02-18T14:39:48.5343426+00:00",
        lastReportAt: "2021-02-18T14:39:48.5343426+00:00",
        online: true
    }
];
const getNodes = (req: Request, resp: Response) => {
    resp.json({
        success: true,
        data: list
    });
}

const allClientReload = (req: Request, resp: Response) => {
    resp.json({
        message: "",
        success: true
    });
}

export default {
    'GET /servernode/all': getNodes,
    'POST /RemoteServerProxy/AllClients_Reload': allClientReload
  };