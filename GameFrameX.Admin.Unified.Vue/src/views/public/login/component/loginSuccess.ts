// 登录成功后保存凭据、验证应用选择并初始化当前授权菜单。
import type {Router} from 'vue-router';
import {local, session} from '../../../../utils/storage';
import {ACCESS_TOKEN_KEY} from '../../../../utils/request';
import {loginDestination} from '../../../../router/applicationPath';
import {showSuccess} from '../../../../utils/message';
import {formatAxis} from '../../../../utils/formatTime';
import {nextLoading} from '../../../../utils/loading';
import {t} from '../../../../i18n/index';
import {useApplicationStore} from '../../../../stores/application';

export const completeSignIn = async (
    accessToken: string | any,
    router: Router,
    welcomeText?: string,
): Promise<void> => {
  useApplicationStore().reset();
  local.set(ACCESS_TOKEN_KEY, accessToken);
  session.set('token', accessToken);

  await router.replace(loginDestination(router.currentRoute.value.query.redirect));

  const greeting = t(`message.login.greeting.${formatAxis(new Date())}`);
  showSuccess(`${greeting}，${welcomeText ?? t('message.login.signInText')}`);
  nextLoading.start();
};
