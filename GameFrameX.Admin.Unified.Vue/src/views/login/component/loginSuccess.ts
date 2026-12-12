// 登录成功后保存凭据、验证应用选择并初始化当前授权菜单。
import type {Router} from 'vue-router';
import {local, session} from '../../../utils/storage';
import {ACCESS_TOKEN_KEY, clearTokens} from '../../../utils/axiosUtils';
import {initBackEndControlRoutes} from '../../../router/backEnd';
import {showSuccess, showWarning} from '../../../utils/message';
import {formatAxis} from '../../../utils/formatTime';
import {nextLoading} from '../../../utils/loading';
import {t} from '../../../i18n/index';
import {useApplicationStore} from '../../../stores/application';

export const completeSignIn = async (
    accessToken: string | any,
    router: Router,
    welcomeText?: string,
): Promise<void> => {
  useApplicationStore().reset();
  local.set(ACCESS_TOKEN_KEY, accessToken);
  session.set('token', accessToken);

  const isNoPower = await initBackEndControlRoutes();
  if (isNoPower) {
    showWarning(t('message.login.account.noPermission'));
    clearTokens();
    return;
  }

  await router.push('/application-context');

  const greeting = t(`message.login.greeting.${formatAxis(new Date())}`);
  showSuccess(`${greeting}，${welcomeText ?? t('message.login.signInText')}`);
  nextLoading.start();
};
