<template>
    <section class="application-empty" role="status">
        <h2>{{ application.loadFailed ? t('applicationContext.failed') : application.selectedApplicationId ? t('applicationContext.selected') : application.applications.length ? t('applicationContext.prompt') : t('applicationContext.empty') }}</h2>
        <p>{{ t('applicationContext.count', {count: application.applications.length}) }}</p>
    </section>
</template>

<script setup lang="ts">
import {useI18n} from 'vue-i18n';
import {useApplicationStore} from '../../../../stores/application';
const {t} = useI18n();
const application = useApplicationStore();
</script>

<style scoped>
.application-empty { padding: 32px; color: var(--p-text-color); }
h2 { font-size: 1.25rem; line-height: 1.5; margin: 0 0 12px; }
p { color: var(--p-text-muted-color); }
</style>
