<template>
  <Toolbar class="layout-topbar">
    <template #end>
      <ApplicationSelector/>
      <ServerSelector v-if="showTopBarServerSelector && application.selectedApplicationId && !application.loading && canSelectServer" class="global-server-selector"/>
      <User/>
    </template>
  </Toolbar>
</template>

<script setup lang="ts" name="layoutBreadcrumbIndex">
import {computed, defineAsyncComponent} from 'vue';
import Toolbar from 'primevue/toolbar';
import ServerSelector from '/@/components/server-selector/ServerSelector.vue';
import {useUserInfoStore} from '../../../stores/userInfo';
import ApplicationSelector from '/@/components/application-selector/ApplicationSelector.vue';
import {useApplicationStore} from '../../../stores/application';

// 暂时隐藏顶栏选服入口；改为 true 即可按原授权条件恢复。
const showTopBarServerSelector = false;
const userStore = useUserInfoStore();
const application = useApplicationStore();
const canSelectServer = computed(() => userStore.userInfos.authBtnList?.includes('gameAreaEntity:page'));

// eslint-disable-next-line @typescript-eslint/naming-convention -- Vue 组件占位变量（defineAsyncComponent/defineComponent 绑定），按 Vue 风格指南保持 PascalCase
const User = defineAsyncComponent(() => import('/@/layout/navigationBars/topBar/UserDropdown.vue'));
</script>

<style scoped lang="scss">
.layout-topbar {
  height: 50px;
  padding: 0;

  :deep(.p-toolbar-start),
  :deep(.p-toolbar-center),
  :deep(.p-toolbar-end) {
    display: flex;
    align-items: center;
    gap: 8px;
  }
}
.global-server-selector {
  max-width: 220px;
  :deep(.p-select) { width: 180px; }
  @include bp-down(sm) {
    max-width: 150px;
    :deep(.p-select) { width: 130px; }
  }
}
</style>