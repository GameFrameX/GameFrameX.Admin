<template>
  <BaseEditDialog
    ref="dialogRef"
    :title="props.title"
    :addApi="saveNewRole"
    :updateApi="saveExistingRole"
    :rules="rules"
    :beforeSubmit="beforeSubmit"
    idCheckMode="system"
    scrollable
    @reloadTable="emit('query')"
  >
    <template #default="{ ruleForm }">
      <div style="grid-column: 1 / -1; display: grid; grid-template-columns: auto 1fr; gap: 12px 16px; align-items: start;">
        <FormLabel name="name">{{ t('system.role.roleName') }}</FormLabel>
        <FormField name="name" v-slot="{ props: fProps, invalid, error }">
          <FieldHelp name="name" :label="t('system.role.roleName')" kind="text">
            <InputText v-bind="fProps" v-model="ruleForm.name" :placeholder="t('system.role.roleName')" class="w-full"/>
          </FieldHelp>
          <Message v-if="invalid" severity="error" size="small" variant="simple">{{ error }}</Message>
        </FormField>
        <FormLabel name="code">{{ t('system.role.roleCode') }}</FormLabel>
        <FormField name="code" v-slot="{ props: fProps, invalid, error }">
          <FieldHelp name="code" :label="t('system.role.roleCode')" kind="text">
            <InputText v-bind="fProps" v-model="ruleForm.code" :placeholder="t('system.role.roleCode')" class="w-full" :disabled="ruleForm.code == 'sys_admin' && ruleForm.id != undefined"/>
          </FieldHelp>
          <Message v-if="invalid" severity="error" size="small" variant="simple">{{ error }}</Message>
        </FormField>
        <FormLabel>{{ t('common.label.sort') }}</FormLabel>
        <div><FieldHelp name="orderNo" :label="t('common.label.sort')" kind="number"><InputNumber v-model="ruleForm.orderNo" :placeholder="t('common.label.sort')" class="w100"/></FieldHelp></div>
        <FormLabel>{{ t('common.label.status') }}</FormLabel>
        <div><FieldHelp name="isEnabled" :label="t('common.label.status')" kind="toggle"><ToggleSwitch v-model="ruleForm.isEnabled"/></FieldHelp></div>
        <FormLabel>{{ t('common.label.remark') }}</FormLabel>
        <div><FieldHelp name="remark" :label="t('common.label.remark')" kind="textarea"><Textarea v-model="ruleForm.remark" :placeholder="t('common.form.pleaseInput')" class="w-full" autoResize/></FieldHelp></div>
        <FormLabel>{{ t('system.role.menuPermission') }}</FormLabel>
        <div v-block-loading="loading">
          <Tree ref="treeRef" :value="menuTreeNodes" v-model:selectionKeys="selectedMenuKeys" selectionMode="checkbox" v-model:expandedKeys="menuExpandedKeys" class="w-full" :metaKeySelection="false"/>
        </div>
      </div>
    </template>
  </BaseEditDialog>
</template>

<script lang="ts" setup>
import FieldHelp from '../../../../../components/form-help-text/FieldHelp.vue'
import {ref} from 'vue'
import FormField from '@primevue/forms/formfield'
import Message from 'primevue/message'
import Tree from 'primevue/tree';
import type {TreeNode} from 'primevue/treenode';
import BaseEditDialog from '../../../../../components/base-edit-dialog/index.vue'
import {auth} from '../../../../../utils/authFunction';
import {globalMenuListGet, globalMenuLoginMenuTreeGet} from '../../../../../api/globalMenu';
import {roleAddPost, roleUpdatePost, roleOwnMenuListGet} from '../../../../../api/role';
import type {MenuResponse} from '../../../../../api/globalMenu/types'
import {useApplicationStore} from '../../../../../stores/application'
import {isEnabled} from '../../../../../utils/isEnabled'

import InputText from 'primevue/inputtext';
import Textarea from 'primevue/textarea';
import InputNumber from 'primevue/inputnumber';
import ToggleSwitch from 'primevue/toggleswitch';

var props = defineProps({title: {type: String, default: ''}})
const emit = defineEmits(['query'])

const application = useApplicationStore()

// 保存角色可能推进全局授权版本；在交还操作权之前刷新本人权限，避免下一次打开编辑框时才重建路由。
const saveRole = async <T,>(mutation: Promise<T>) => {
  const response = await mutation
  await application.revalidateAccess(true)
  return response
}
const saveNewRole = (params: Parameters<typeof roleAddPost>[0]) => saveRole(roleAddPost(params))
const saveExistingRole = (params: Parameters<typeof roleUpdatePost>[0]) => saveRole(roleUpdatePost(params))

const dialogRef = ref()
const treeRef = ref()
const loading = ref(false)
const menuTreeNodes = ref<TreeNode[]>([])
const selectedMenuKeys = ref<Record<string, {checked: boolean; partialChecked: boolean}>>({})
const unlistedMenuIds = ref<number[]>([])
const menuExpandedKeys = ref<Record<string, boolean>>({})

type RoleMenuNode = Pick<MenuResponse, 'id' | 'meta'> & { title?: string | null; children?: RoleMenuNode[] | null }
const convertMenuToTreeNodes = (data: RoleMenuNode[]): TreeNode[] => {
  return data.map(item => ({
    key: String(item.id),
    label: item.title ?? item.meta?.title ?? '',
    data: item,
    children: item.children ? convertMenuToTreeNodes(item.children) : [],
  }));
};



const expandAllMenuNodes = () => {
  const keys: Record<string, boolean> = {};
  const expandRecursive = (items: TreeNode[]) => {
    for (const item of items) {
      if (item.children && item.children.length > 0) {
        keys[item.key] = true;
        expandRecursive(item.children);
      }
    }
  };
  expandRecursive(menuTreeNodes.value);
  menuExpandedKeys.value = keys;
};

const loadMenuCatalog = async (usage: number, request: number) => {
  loading.value = true
  try {
    const res = auth('systemMenu:list') ? await globalMenuListGet() : await globalMenuLoginMenuTreeGet({}, usage)
    if (request !== openRequest) return
    menuTreeNodes.value = convertMenuToTreeNodes(res.data.data ?? [])
    expandAllMenuNodes()
  } finally {
    if (request === openRequest) loading.value = false
  }
}



const rules = {
  name: [{required: true, message: t('system.role.roleName') + t('common.form.required'), trigger: 'blur'}],
  code: [{required: true, message: t('system.role.roleCode') + t('common.form.required'), trigger: 'blur'}],
}

const beforeSubmit = (form: any) => ({
  id: form.id,
  name: form.name,
  code: form.code,
  orderNo: form.orderNo,
  isEnabled: isEnabled(form),
  remark: form.remark,
  menuIdList: [
    ...Object.entries(selectedMenuKeys.value)
      .filter(([, selection]) => selection.checked || selection.partialChecked)
      .map(([key]) => Number(key)),
    ...unlistedMenuIds.value,
  ],
  rowVersion: form.rowVersion,
})

const restoreMenuSelection = (menuIds: number[]) => {
  const unlistedIds = new Set(menuIds.map(String))
  const selection: typeof selectedMenuKeys.value = {}
  const restoreNode = (node: TreeNode): {checked: boolean; partialChecked: boolean} => {
    const assigned = unlistedIds.delete(node.key)
    const children = (node.children ?? []).map(restoreNode)
    const checked = assigned && children.every(child => child.checked)
    const partialChecked = !checked && (assigned || children.some(child => child.checked || child.partialChecked))
    if (checked || partialChecked) selection[node.key] = {checked, partialChecked}
    return {checked, partialChecked}
  }
  menuTreeNodes.value.forEach(restoreNode)
  selectedMenuKeys.value = selection
  unlistedMenuIds.value = [...unlistedIds].map(Number)
}

let openRequest = 0
defineExpose({
  openDialog: async (row: any) => {
    const request = ++openRequest
    await loadMenuCatalog(row.usage ?? 0, request)
    if (request !== openRequest) return
    const response = row.id == null ? undefined : await roleOwnMenuListGet({id: row.id})
    if (request !== openRequest) return
    restoreMenuSelection(response?.data.data ?? [])
    await dialogRef.value?.openDialog(row)
  }
})
</script>

<style lang="scss" scoped>
</style>
