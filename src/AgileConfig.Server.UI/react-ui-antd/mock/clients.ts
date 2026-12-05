import { Request, Response } from 'express';

const getClients = (req: Request, resp: Response) => {
    const list = [
        {
            appId: "cc",
            id: "77d21f83-e7cc-4006-881b-adb8698878b3",
            address: "0d9e8f7a6b5c4d3e2f1a0b9c8d7e6f5a",
            env: "DEV",
            lastHeartbeatTime: "2021-02-18T14:51:49.8073044+08:00",
        }
    ];

    resp.json({
        current: 1,
        pageSize: 20,
        success: true,
        total:30,
        data: list
    });
}

const reloadClientConfig =  (req: Request, resp: Response) => {
    resp.json({
        success: true,
    });
}

const clientOffline = (req: Request, resp: Response) => {
    resp.json({
        success: true,
    });
}

export default {
    'GET /report/SearchServerNodeClients': getClients,
    'POST /RemoteServerProxy/Client_Reload': reloadClientConfig,
    'POST /RemoteServerProxy/Client_Offline': clientOffline
  };