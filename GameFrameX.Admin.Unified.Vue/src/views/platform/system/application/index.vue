<template>
  <div class="application-management">
    <Card>
      <template #content>
        <div class="flex flex-wrap align-items-center justify-content-between gap-3 mb-3">
          <div>
            <h2 class="m-0">{{ t('application.title') }}</h2>
            <p class="mb-0">{{ t('application.visibleOnly') }}</p>
          </div>
          <div class="flex gap-2">
            <Button :label="t('application.refresh')" :loading="store.loading" @click="refresh" />
            <Button v-if="auth('application:add')" :label="t('application.create')" @click="openCreate" />
          </div>
        </div>
        <Message v-if="error" severity="error" class="mb-3">{{ error }}</Message>
        <DataTable :value="store.applications" :loading="store.loading" dataKey="id">
          <template #empty>{{ t('application.empty') }}</template>
          <Column field="id" :header="t('application.applicationId')" headerStyle="text-align: right"
                  bodyStyle="text-align: right; white-space: nowrap" bodyClass="tabular-nums" />
          <Column field="name" :header="t('application.name')" />
          <Column field="code" :header="t('application.code')" />
          <Column :header="t('application.actions')">
            <template #body="{ data }">
              <Button :label="store.selectedApplicationId === data.id ? t('application.selected') : t('application.select')"
                      :disabled="store.selectedApplicationId === data.id || store.loading" @click="select(data.id)" />
            </template>
          </Column>
        </DataTable>
        <p aria-live="polite">{{ t('application.total', { count: store.applications.length }) }}</p>
      </template>
    </Card>
    <Dialog v-model:visible="creating" modal :header="t('application.create')" :style="{ width: '32rem', maxWidth: '95vw' }" :closable="!saving">
      <form class="flex flex-column gap-3" @submit.prevent="create">
        <div class="flex flex-column gap-2">
          <label for="application-name">{{ t('application.name') }}</label>
          <InputText id="application-name" v-model="form.name" required maxlength="64" :disabled="saving" autofocus />
        </div>
        <div class="flex flex-column gap-2">
          <label for="application-code">{{ t('application.code') }}</label>
          <InputText id="application-code" v-model="form.code" required maxlength="64" :disabled="saving" />
        </div>
        <div class="flex flex-column gap-2">
          <label for="application-remark">{{ t('application.remark') }}</label>
          <Textarea id="application-remark" v-model="form.remark" maxlength="256" :disabled="saving" />
        </div>
        <Message v-if="formError" severity="error">{{ formError }}</Message>
        <div class="flex justify-content-end gap-2">
          <Button :label="t('application.cancel')" severity="secondary" :disabled="saving" @click="creating = false" />
          <Button type="submit" :label="t('application.save')" :loading="saving" />
        </div>
      </form>
    </Dialog>
  </div>
</template>

<script setup lang="ts">
import { reactive, ref, watch } from 'vue';
import Card from 'primevue/card';
import DataTable from 'primevue/datatable';
import Column from 'primevue/column';
import Button from 'primevue/button';
import Dialog from 'primevue/dialog';
import InputText from 'primevue/inputtext';
import Textarea from 'primevue/textarea';
import Message from 'primevue/message';
import { Application } from '../../../../api/application';
import { getAPI } from '../../../../utils/request';
import { auth } from '../../../../utils/authFunction';
import { useApplicationStore } from '../../../../stores/application';
import { showSuccess } from '../../../../utils/message';
defineOptions({ name: 'applicationManagement' });

const store = useApplicationStore();
const creating = ref(false);
const saving = ref(false);
const error = ref('');
const formError = ref('');
const form = reactive({ name: '', code: '', remark: '' });
watch(() => store.revision, () => { creating.value = false; formError.value = ''; });
function openCreate() {
  Object.assign(form, { name: '', code: '', remark: '' });
  formError.value = '';
  creating.value = true;
}
async function refresh() {
  error.value = '';
  try { await store.refresh(); } catch { error.value = t('application.loadFailed'); }
}
async function select(id: string) {
  error.value = '';
  try { await store.selectApplication(id); } catch { error.value = t('application.loadFailed'); }
}
async function create() {
  if (saving.value || !auth('application:add')) return;
  if (!form.name.trim() || !form.code.trim()) { formError.value = t('application.required'); return; }
  saving.value = true;
  formError.value = '';
  try {
    const result = await getAPI(Application).applicationAddPost({ name: form.name.trim(), code: form.code.trim(), remark: form.remark.trim() });
    const id = result.data.data?.id;
    await store.refresh();
    if (id) await store.selectApplication(id);
    creating.value = false;
    showSuccess(t('application.created'));
  } catch { formError.value = t('application.saveFailed'); }
  finally { saving.value = false; }
}
</script>
