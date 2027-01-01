<template>
  <div class="sys-notice-container">
    <Dialog v-model:visible="state.dialogVisible" :draggable="true" :modal="true" :closable="true" :style="{width: 'min(600px, calc(100vw - 32px))'}">
      <template #header>
        <div>
          <i class="fa-solid fa-pen-to-square" style="margin-right: 3px; font-size: 16px; vertical-align: middle"></i>
          <span> {{ props.title }} </span>
        </div>
      </template>
      <form @submit.prevent ref="ruleFormRef">
        <div class="grid" style="gap: 0px">
          <div class="col-12 mb20">
            <div class="field mb20">
              <FormLabel required>{{ t('system.openAccess.accessName') }}</FormLabel>
              <FieldHelp name="accessKey" :label="t('system.openAccess.accessName')" kind="text" required>
                <InputText v-model="state.ruleForm.accessKey" :placeholder="t('system.openAccess.accessName')" class="w100"/>
              </FieldHelp>
            </div>
          </div>
          <div class="col-12 mb20">
            <div class="field mb20">
              <FormLabel required>{{ t('system.openAccess.authToken') }}</FormLabel>
              <div class="flex">
                <FieldHelp name="accessSecret" :label="t('system.openAccess.authToken')" kind="text" required>
                  <InputText v-model="state.ruleForm.accessSecret" :placeholder="t('system.openAccess.authToken')" class="w100"/>
                </FieldHelp>
                <Button severity="secondary" v-auth="'systemOpenAccess:createSecret'" @click="createSecret">生成密钥</Button>
              </div>
            </div>
          </div>
          <div class="col-6 mb20">
            <div class="field mb20">
              <FormLabel required>{{ t('message.system.openAccess.bindUser') }}</FormLabel>
              <FieldHelp name="bindUserId" :label="t('message.system.openAccess.bindUser')" kind="select" required>
                <Select v-model="state.ruleForm.bindUserId" :options="userDataOptions" optionLabel="label" optionValue="id" placeholder="绑定用户" filter showClear class="w100"/>
              </FieldHelp>
            </div>
          </div>
        </div>
      </form>
      <template #footer>
        <Button severity="secondary" @click="cancel">{{ t('common.button.cancel') }}</Button>
        <Button @click="submit">{{ t('common.button.confirm') }}</Button>
      </template>
    </Dialog>
  </div>
</template>

<script lang="ts" setup name="systemOpenAccessEdit">
import FieldHelp from '../../../../../components/form-help-text/FieldHelp.vue'

import {reactive, ref, computed} from 'vue';

import {systemOpenAccessUpdatePost, systemOpenAccessAddPost, systemOpenAccessCreateSecretPost} from '../../../../../api/systemOpenAccess';
import {userPagePost} from '../../../../../api/user';
import type {UserResponse} from '../../../../../api/user/types';
import {UpdateOpenAccessInput} from '../../../../../api/_shared/data-contracts';
import {MAX_PAGE_SIZE} from '../../../../../constants/pagination';

const props = defineProps({
  title: String,
});
const emits = defineEmits(['query']);
const ruleFormRef = ref();
const state = reactive({
  dialogVisible: false,
  ruleForm: {} as UpdateOpenAccessInput,
  userData: [] as Array<UserResponse>,
});

const userDataOptions = computed(() => {
  return state.userData.map((item: any) => ({
    id: item.id,
    label: `${item.account}(${item.realName})`,
  }));
});

const openDialog = async (row: any) => {
  state.ruleForm = JSON.parse(JSON.stringify(row));
  state.dialogVisible = true;
  ruleFormRef.value?.resetFields?.();

  await loadUsers();
};

const closeDialog = () => {
  emits('query');
  state.dialogVisible = false;
};

const cancel = () => {
  state.dialogVisible = false;
};

const submit = () => {
  if (!state.ruleForm.accessKey) return;
  if (!state.ruleForm.accessSecret) return;
  (async () => {
    if (state.ruleForm.id != undefined && state.ruleForm.id > 0) {
      await systemOpenAccessUpdatePost(state.ruleForm);
    } else {
      await systemOpenAccessAddPost(state.ruleForm);
    }
    closeDialog();
  })();
};

const loadUsers = async () => {
  const users: UserResponse[] = [];
  let page = 1;
  let hasNextPage = true;
  while (hasNextPage) {
    const response = await userPagePost({page, pageSize: MAX_PAGE_SIZE, orderBy: 'Id'});
    const result = response.data.data;
    users.push(...(result?.items ?? []));
    hasNextPage = result?.hasNextPage ?? page < (result?.totalPages ?? 0);
    page += 1;
  }
  state.userData = users;
};

const createSecret = async () => {
  var res = await systemOpenAccessCreateSecretPost();
  state.ruleForm.accessSecret = res.data.data?.secret ?? '';
};

defineExpose({openDialog});
</script>
