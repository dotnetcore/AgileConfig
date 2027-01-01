/** Request utility for network calls. Detailed API docs: https://github.com/umijs/umi-request */
import { extend, RequestOptionsInit } from 'umi-request';
import { notification } from 'antd';
import { getToken } from './authority';
import { history, getLocale } from '@umijs/max';
import { SERVICE_UNAVAILABLE_EVENT } from '@/components/DatabaseStatusBanner/notice';

const codeMessage = {
  200: '服务器成功返回请求的数据。',
  201: '新建或修改数据成功。',
  202: '一个请求已经进入后台排队（异步任务）。',
  204: '删除数据成功。',
  400: '发出的请求有错误，服务器没有进行新建或修改数据的操作。',
  401: '用户没有权限（令牌、用户名、密码错误）。',
  403: '用户得到授权，但是访问是被禁止的。',
  404: '发出的请求针对的是不存在的记录，服务器没有进行操作。',
  406: '请求的格式不可得。',
  410: '请求的资源被永久删除，且不会再得到的。',
  422: '当创建一个对象时，发生一个验证错误。',
  500: '服务器发生错误，请检查服务器。',
  502: '网关错误。',
  503: '服务不可用，服务器暂时过载或维护。',
  504: '网关超时。',
};

/** Error handler */
const errorHandler = (error: { response: Response }): Response => {
  const { response } = error;
  if (response && response.status) {
    const errorText = codeMessage[response.status as keyof typeof codeMessage] || response.statusText;
    const { status, url } = response;

    if (status === 503) {
      window.dispatchEvent(new Event(SERVICE_UNAVAILABLE_EVENT));
    }
    if (status === 401 || status === 403) {
      if (window.location.pathname !== '/user/login') {
        history.replace({
          pathname: '/user/login',
        });
      }
    }else {
      notification.error({
        message: `请求错误 ${status}: ${url}`,
        description: errorText,
      });
    }
  } else if (!response) {
    notification.error({
      description: '您的网络发生异常，无法连接服务器',
      message: '网络异常',
    });
  }
  return response;
};

const authHeaderInterceptor = (url: string, options: RequestOptionsInit) => {
  const authHeader = { Authorization: 'Bearer ' + getToken() };
  const currentLocale = getLocale();
  
  // Map locale to accept-language header
  const languageMap: { [key: string]: string } = {
    'zh-CN': 'zh-CN,zh;q=0.9',
    'en-US': 'en-US,en;q=0.9',
  };
  
  const acceptLanguage = languageMap[currentLocale] || 'en-US,en;q=0.9';
  
  const headers = {
    ...authHeader,
    'Accept-Language': acceptLanguage,
  };
  
  return {
    url: `${url}`,
    options: { ...options, interceptors: true, headers },
  };
};

let requestPrefix = '';
const { NODE_ENV } = process.env;
if (NODE_ENV === 'development') {
  requestPrefix = 'http://localhost:5000/';
  //requestPrefix = 'http://agileconfig_server.xbaby.xyz/';
}
/** Configure default request parameters */
const request = extend({
  prefix: requestPrefix,
  errorHandler, // default error handler
  credentials: 'same-origin', // whether requests include cookies by default
});

request.interceptors.request.use(authHeaderInterceptor);

export default request;
