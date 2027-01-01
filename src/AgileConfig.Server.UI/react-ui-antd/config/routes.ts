export default [
  {
    path: '/',
    component: '../layouts/BlankLayout',
    routes: [
      {
        path: '/user',
        component: '../layouts/UserLayout',
        routes: [
          {
            name: 'login',
            path: '/user/login',
            component: './User/login',
          },
          {
            name: 'initPassword',
            path: '/user/initPassword',
            component: './User/initPassword',
          }
        ],
      },
      {
        path: '/oidc',
        component: '../layouts/BlankLayout',
        routes: [
          {
            name: 'login',
            path: '/oidc/login',
            component: './OIDC',
          },
        ],
      },
      {
        path: '/',
        component: '../layouts/SecurityLayout',
        routes: [
          {
            path: '/',
            component: '../layouts/BasicLayout',
            routes: [
              { path: '/', redirect: '/home' },
              { path: '/index.html', redirect: '/home' },
              // `group` places the entry in the grouped side menu built by BasicLayout.
              {
                name: 'home', icon: 'Dashboard', path: '/home', component: './Home',
                category: 'Application', group: 'overview'
              },
              {
                name: 'list.app-list', icon: 'Appstore', path: '/app', component: './Apps',
                category: 'Application', group: 'config'
              },
              {
                name: 'list.config-list', icon: 'Table', path: '/app/config/:app_id/:app_name', component: './Configs',
                hideInMenu: true, category: 'Configuration', group: 'config'
              },
              {
                name: 'list.node-list', icon: 'Database', path: '/node', component: './Nodes',
                category: 'Node', group: 'runtime'
              },
              {
                name: 'list.client-list', icon: 'Shrink', path: '/client', component: './Clients',
                category: 'Client', group: 'runtime'
              },
              {
                name: 'list.service-list', icon: 'Cloud', path: '/service', component: './Services',
                category: 'Service', group: 'runtime'
              },
              {
                name: 'list.user-list', icon: 'User', path: '/users', component: './User',
                category: 'User', group: 'system'
              },
              {
                name: 'list.role-list', icon: 'SafetyCertificate', path: '/roles', component: './Role',
                category: 'Role', group: 'system'
              },
              {
                name: 'list.logs-list', icon: 'Bars', path: '/logs', component: './Logs',
                category: 'Log', group: 'system'
              },
              { component: './404' },
            ],
          },
          { component: './404' },
        ],
      },
    ],
  },
  { component: './404' },
];
