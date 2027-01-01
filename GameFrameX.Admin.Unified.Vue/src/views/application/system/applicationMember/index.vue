<template>
  <Card class="application-members">
    <template #content>
      <h2 class="mt-0">{{ t('application.members') }}</h2>
      <Message v-if="!canRead" severity="warn">{{ t('application.noMemberAccess') }}</Message>
      <template v-else>
        <p>{{ t('application.memberScope', { name: currentName }) }}</p>
        <form class="flex flex-wrap gap-2 align-items-end mb-3" @submit.prevent="search">
          <div class="flex flex-column gap-2">
            <label for="member-account-filter">{{ t('application.account') }}</label>
            <InputText id="member-account-filter" v-model="account" />
          </div>
          <Button type="submit" :label="t('application.search')" :loading="loading" />
          <Button :label="t('application.refresh')" :loading="loading" @click="load" />
          <Button v-if="auth('applicationMember:grant')" :label="t('application.grant')" :disabled="loading" @click="openGrant()" />
        </form>
        <Message v-if="error" severity="error" class="mb-3">{{ error }}</Message>
        <DataTable :value="members" :loading="loading" dataKey="userId" lazy paginator :rows="pageSize" :totalRecords="total"
                   :first="(pageNumber - 1) * pageSize" @page="changePage">
          <template #empty>{{ t('application.noMembers') }}</template>
          <Column field="account" :header="t('application.account')" />
          <Column field="realName" :header="t('application.realName')" />
          <Column field="userId" :header="t('application.userId')" />
          <Column :header="t('application.roles')">
            <template #body="{ data }">
              <div class="flex flex-wrap gap-2">
                <div v-for="role in data.roles" :key="role.id" class="flex align-items-center gap-1">
                  <Tag :value="role.name" />
                  <Button v-if="auth('applicationMember:revoke')" :label="t('application.revokeRole', { name: role.name })"
                          size="small" text severity="danger" :disabled="saving" @click="revoke(data, [role.id])" />
                </div>
              </div>
            </template>
          </Column>
          <Column :header="t('application.actions')">
            <template #body="{ data }">
              <div class="flex flex-wrap gap-2">
                <Button v-if="auth('applicationMember:grant')" :label="t('application.grant')" size="small" :disabled="saving" @click="openGrant(data)" />
                <Button v-if="auth('applicationMember:revoke')" :label="t('application.revokeAll')" severity="danger" size="small" :disabled="saving" @click="revoke(data, [])" />
              </div>
            </template>
          </Column>
        </DataTable>
        <p aria-live="polite">{{ t('application.total', { count: total }) }}</p>
      </template>
      <Dialog v-model:visible="granting" modal :header="t('application.grant')" :style="{ width: '34rem', maxWidth: '95vw' }" :closable="!saving">
        <form class="flex flex-column gap-3" @submit.prevent="grant">
          <p class="m-0">{{ t('application.grantScope', { name: currentName }) }}</p>
          <div class="flex flex-column gap-2">
            <label for="member-user-id">{{ t('application.userId') }}</label>
            <InputText id="member-user-id" v-model="userId" inputmode="numeric" pattern="[1-9][0-9]*" required :disabled="saving || editingMember" aria-describedby="member-id-help" />
            <small id="member-id-help">{{ t('application.existingAccount') }}</small>
          </div>
          <div class="flex flex-column gap-2">
            <label id="member-role-label" for="member-role">{{ t('application.roles') }}</label>
            <MultiSelect inputId="member-role" v-model="roleIds" :options="roles" optionLabel="name" optionValue="id"
                         :placeholder="t('application.chooseRoles')" :disabled="saving || rolesLoading" aria-labelledby="member-role-label" />
          </div>
          <Message v-if="formError" severity="error">{{ formError }}</Message>
          <div class="flex justify-content-end gap-2">
            <Button :label="t('application.cancel')" severity="secondary" :disabled="saving" @click="granting = false" />
            <Button type="submit" :label="t('application.save')" :loading="saving" :disabled="rolesLoading || !roleIds.length" />
          </div>
        </form>
      </Dialog>
    </template>
  </Card>
</template>

<script setup lang="ts">
import { computed, onBeforeUnmount, ref, watch } from 'vue';
import Card from 'primevue/card';
import DataTable from 'primevue/datatable';
import type { DataTablePageEvent } from 'primevue/datatable';
import Column from 'primevue/column';
import Button from 'primevue/button';
import Dialog from 'primevue/dialog';
import InputText from 'primevue/inputtext';
import MultiSelect from 'primevue/multiselect';
import Message from 'primevue/message';
import Tag from 'primevue/tag';
import { ApplicationMember } from '../../../../api/applicationMember';
import type { ApplicationMemberResponse, ApplicationMemberRoleResponse } from '../../../../api/applicationMember/types';
import { getAPI } from '../../../../utils/request';
import { auth } from '../../../../utils/authFunction';
import { useApplicationStore } from '../../../../stores/application';
import { showConfirm, showSuccess } from '../../../../utils/message';

import { isAxiosError } from 'axios';
defineOptions({ name: 'applicationMembers' });

const store = useApplicationStore();
const api = getAPI(ApplicationMember);
const canRead = computed(() => !!store.selectedApplicationId && auth('applicationMember:page'));
const currentName = computed(() => store.applications.find(item => item.id === store.selectedApplicationId)?.name ?? '');
const members = ref<ApplicationMemberResponse[]>([]);
const roles = ref<ApplicationMemberRoleResponse[]>([]);
const roleIds = ref<string[]>([]);
const total = ref(0);
const pageNumber = ref(1);
const pageSize = 20;
const account = ref('');
const loading = ref(false);
const saving = ref(false);
const rolesLoading = ref(false);
const granting = ref(false);
const editingMember = ref(false);
const userId = ref('');
const error = ref('');
const formError = ref('');
let epoch = 0;
let query = 0;
function clear() {
  epoch++;
  query++;
  members.value = [];
  roles.value = [];
  roleIds.value = [];
  total.value = 0;
  pageNumber.value = 1;
  account.value = '';
  userId.value = '';
  granting.value = false;
  loading.value = false;
  rolesLoading.value = false;
  error.value = '';
  formError.value = '';
}
watch(() => [store.selectedApplicationId, store.revision, canRead.value], () => { clear(); void load(); }, { immediate: true });
onBeforeUnmount(clear);
async function load() {
  if (!canRead.value) return;
  const request = ++query;
  const context = epoch;
  const applicationId = store.selectedApplicationId!;
  loading.value = true;
  members.value = [];
  total.value = 0;
  error.value = '';
  try {
    const result = await api.applicationMemberPagePost({ applicationId, account: account.value.trim(), page: pageNumber.value, pageSize });
    if (request !== query || context !== epoch) return;
    members.value = result.data.data?.items ?? [];
    total.value = result.data.data?.total ?? 0;
  } catch (cause) {
    if (request === query && context === epoch) {
      clear();
      error.value = t('application.loadFailed');
      if (isAxiosError(cause) && [403, 404].includes(cause.response?.status ?? 0)) {
        await store.refresh().catch(() => undefined);
      }
    }
  } finally { if (request === query && context === epoch) loading.value = false; }
}
function search() { pageNumber.value = 1; void load(); }
function changePage(event: DataTablePageEvent) { pageNumber.value = event.page + 1; void load(); }
async function openGrant(member?: ApplicationMemberResponse) {
  if (!canRead.value || !auth('applicationMember:grant') || !auth('applicationMember:grantableRoles')) return;
  const context = epoch;
  userId.value = member?.userId ? String(member.userId) : '';
  editingMember.value = !!member;
  roleIds.value = [];
  roles.value = [];
  formError.value = '';
  granting.value = true;
  rolesLoading.value = true;
  try {
    const result = await api.applicationMemberGrantableRolesPost({ applicationId: store.selectedApplicationId! });
    if (context === epoch && granting.value) roles.value = result.data.data ?? [];
  } catch (cause) {
    if (context === epoch) {
      formError.value = t('application.loadFailed');
      await refreshIfDenied(cause);
    }
  }
  finally { if (context === epoch) rolesLoading.value = false; }
}
async function grant() {
  if (saving.value || !canRead.value || !auth('applicationMember:grant')) return;
  const target = Number(userId.value);
  if (!/^[1-9]\d*$/.test(userId.value) || !Number.isSafeInteger(target) || !roleIds.value.length) {
    formError.value = t('application.required');
    return;
  }
  const context = epoch;
  const applicationId = store.selectedApplicationId!;
  saving.value = true;
  try {
    await api.applicationMemberGrantPost({ applicationId, userId: userId.value, roleIds: roleIds.value.map(Number) });
    if (context !== epoch) return;
    granting.value = false;
    showSuccess(t('application.granted'));
    await store.refresh();
    if (context === epoch && store.selectedApplicationId === applicationId) await load();
  } catch (cause) {
    if (context === epoch) {
      formError.value = t('application.saveFailed');
      await refreshIfDenied(cause);
    }
  }
  finally { saving.value = false; }
}
async function revoke(member: ApplicationMemberResponse, revokedRoleIds: (string | undefined)[]) {
  if (saving.value || !canRead.value || !auth('applicationMember:revoke')) return;
  const context = epoch;
  const applicationId = store.selectedApplicationId!;
  try {
    const confirmed = await showConfirm(t('application.confirmRevoke', { account: member.account, name: currentName.value }), t('application.revokeAll'), {
      type: 'danger',
      onAccept: async () => {
        if (context !== epoch || !canRead.value || !auth('applicationMember:revoke')) return;
        saving.value = true;
        await api.applicationMemberRevokePost({ applicationId, userId: member.userId!, roleIds: revokedRoleIds.map(Number) });
      },
    });
    if (!confirmed || context !== epoch) return;
    members.value = [];
    roles.value = [];
    total.value = 0;
    showSuccess(t('application.revoked'));
    await store.refresh();
    if (context === epoch && store.selectedApplicationId === applicationId) await load();
  } catch { if (context === epoch) { await load(); error.value = t('application.saveFailed'); } }
  finally { saving.value = false; }
}
async function refreshIfDenied(cause: unknown) {
  if (isAxiosError(cause) && [403, 404].includes(cause.response?.status ?? 0)) {
    clear();
    await store.refresh().catch(() => undefined);
  }
}
</script>
