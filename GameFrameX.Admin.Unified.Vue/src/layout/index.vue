<template>
  <SplitterLayout />
</template>

<script setup lang="ts" name="layout">
import { onBeforeMount, onUnmounted, defineAsyncComponent } from 'vue'
import mittBus from '../utils/mitt'

// eslint-disable-next-line @typescript-eslint/naming-convention -- Vue 组件占位变量（defineAsyncComponent/defineComponent 绑定），按 Vue 风格指南保持 PascalCase
const SplitterLayout = defineAsyncComponent(() => import('/@/layout/splitter/SplitterLayout.vue'))

const onLayoutResize = () => {
  mittBus.emit('layoutMobileResize', { clientWidth: document.body.clientWidth })
}

onBeforeMount(() => {
  onLayoutResize()
  window.addEventListener('resize', onLayoutResize)
})

onUnmounted(() => {
  window.removeEventListener('resize', onLayoutResize)
})
</script>
