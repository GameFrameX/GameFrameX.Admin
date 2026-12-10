<template>
  <header class="layout-header flex align-items-center flex-shrink-0 min-w-0" v-show="!isTagsViewCurrenFull">
    <div class="flex align-items-center mr-auto min-w-0 flex-shrink-0">
      <Button
        text
        rounded
        class="collapse-btn flex align-items-center justify-content-center"
        :aria-label="menuLabel"
        :aria-expanded="menuOpen"
        @click="onToggleCollapse"
        v-tooltip.bottom="menuLabel"
      >
        <SvgIcon v-if="mobile" name="fa-solid fa-bars" :size="20" />
        <SvgIcon v-else :name="menuOpen ? 'fa-solid fa-outdent' : 'fa-solid fa-indent'" :size="20" />
      </Button>
      <Breadcrumb class="header-breadcrumb"/>
    </div>
    <div class="flex align-items-center flex-shrink-0">
      <TopBar />
    </div>
  </header>
</template>

<script setup lang="ts" name="SplitterHeader">
import { computed, defineAsyncComponent } from 'vue'
import Button from 'primevue/button'
import Tooltip from 'primevue/tooltip'
import { storeToRefs } from 'pinia'
import { useTagsViewRoutesStore } from '../../../stores/tagsViewRoutes'
import { useThemeConfigStore } from '../../../stores/themeConfig'
import { useI18n } from 'vue-i18n'

// script-setup 下指令须以 vXxx 命名才会自动注册（v-tooltip 此前未生效，随外壳改造一并修复）
const vTooltip = Tooltip

// eslint-disable-next-line @typescript-eslint/naming-convention -- Vue 组件占位变量（defineAsyncComponent/defineComponent 绑定），按 Vue 风格指南保持 PascalCase
const TopBar = defineAsyncComponent(() => import('/@/layout/navigationBars/topBar/index.vue'))
// eslint-disable-next-line @typescript-eslint/naming-convention -- Vue 组件占位变量（defineAsyncComponent/defineComponent 绑定），按 Vue 风格指南保持 PascalCase
const Breadcrumb = defineAsyncComponent(() => import('/@/layout/navigationBars/topBar/BreadcrumbBar.vue'))

const storesTagsViewRoutes = useTagsViewRoutesStore()
const props = defineProps<{ mobile: boolean; mobileMenuOpen: boolean }>()
const emit = defineEmits<{ 'toggle-mobile-menu': [] }>()
const storesThemeConfig = useThemeConfigStore()
const { isTagsViewCurrenFull } = storeToRefs(storesTagsViewRoutes)
const { themeConfig } = storeToRefs(storesThemeConfig)
const { t } = useI18n()

const menuOpen = computed(() => props.mobile ? props.mobileMenuOpen : !themeConfig.value.isCollapse)
const menuLabel = computed(() => t(menuOpen.value ? 'layout.header.collapseMenu' : 'layout.header.expandMenu'))

// 切换折叠状态
const onToggleCollapse = () => {
  if (props.mobile) emit('toggle-mobile-menu')
  else themeConfig.value.isCollapse = !themeConfig.value.isCollapse
}
</script>

<style lang="scss" scoped>
// 台面压条：纸面 + 发丝线封底（纸面剧作卡世界）
.layout-header {
  height: 50px;
  padding: 0 16px;
  background: var(--sidebar-paper);
  border-bottom: 1px solid var(--hairline);

  // TopBar 的 Toolbar 透明化，融入纸面压条
  :deep(.layout-topbar) {
    background: transparent;
    border: 0;
    gap: 0;
  }
}

.collapse-btn {
  width: 44px;
  height: 44px;
  flex-shrink: 0;
  // 窄屏下顶栏工具区可能与折叠按钮位置接近，提层保证始终可点
  position: relative;
  z-index: $z-index-local;

  i {
    font-size: 16px;
  }
}

</style>
