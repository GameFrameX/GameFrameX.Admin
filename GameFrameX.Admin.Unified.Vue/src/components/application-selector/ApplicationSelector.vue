<template>
    <div class="application-selector">
        <Select :modelValue="application.selectedApplicationId" :options="application.applications"
                optionLabel="name" optionValue="id" filter
                :loading="application.loading" :disabled="application.loading || application.applications.length === 0"
                :placeholder="t('applicationContext.select')" :aria-label="t('applicationContext.select')"
                :emptyMessage="t('applicationContext.empty')"
                @update:modelValue="selectApplication" />
        <Button v-if="application.loadFailed" severity="secondary" text :label="t('applicationContext.retry')"
                @click="reload" />
    </div>
</template>

<script setup lang="ts">
import Select from 'primevue/select';
import Button from 'primevue/button';
import {useI18n} from 'vue-i18n';
import {useApplicationStore} from '../../stores/application';

const {t} = useI18n();
const application = useApplicationStore();
async function selectApplication(id: string): Promise<void> {
    await application.selectApplication(id).catch(() => undefined);
}
async function reload(): Promise<void> {
    await application.refresh().catch(() => undefined);
}
</script>

<style scoped lang="scss">
.application-selector {
    display: flex;
    align-items: center;
    gap: 8px;
    :deep(.p-select) { width: 200px; }
    @include bp-down(sm) {
        :deep(.p-select) { width: 140px; }
    }
}
</style>
