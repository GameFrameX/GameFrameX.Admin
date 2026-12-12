<template>
  <Drawer v-model:visible="isShowDrawer" :header="t('message.gameBusiness.mail.mailDetail')" @hide="cancel">
    <div style="margin-left: 20px">
      <div class="mb10">
        <label class="font-bold">{{ t('message.gameBusiness.mail.title') }}: </label>
        <b>{{ formInfo.title }}</b>
      </div>
      <div class="mb10">
        <label class="font-bold">{{ t('message.gameBusiness.mail.subTitle') }}: </label>
        <b>{{ formInfo.subTitle }}</b>
      </div>
      <div class="mb10">
        <label class="font-bold">{{ t('message.gameBusiness.mail.body') }}: </label>
        <b>{{ formInfo.body }}</b>
      </div>
      <div class="mb10">
        <label class="font-bold">{{ t('message.gameBusiness.mail.areaId') }}: </label>
        <b>{{ getAreaName(formInfo.areaId) }}</b>
      </div>
      <div class="mb10">
        <label class="font-bold">{{ t('message.gameBusiness.mail.expirationDate') }}: </label>
        {{ formatUnix(formInfo.expirationTime) }}
      </div>
      <div class="mb10">
        <label class="font-bold">{{ t('message.gameBusiness.mail.mailType') }}: </label>
        <b>{{ getEnumDesc(formInfo.mailType, getEnumMailTypeData_Index) }}</b>
      </div>
      <div class="mb10">
        <label class="font-bold">{{ t('message.gameBusiness.mail.sendToAll') }}: </label>
        <Tag :value="t('message.gameBusiness.yes')" v-if="formInfo.isAllPost"/>
        <Tag :value="t('message.gameBusiness.no')" severity="danger" v-else/>
      </div>
      <div class="mb10" v-if="!formInfo.isAllPost">
        <label class="font-bold">{{ t('message.gameBusiness.mail.playerIdList') }}: </label>
        <b>{{ formInfo.playerIdListJson }}</b>
      </div>
      <div class="mb10">
        <label class="font-bold">{{ t('message.gameBusiness.mail.attachmentList') }}:</label>
      </div>
      <div v-for="x in formInfo.attachmentsJson" :key="x.id" style="margin-left: 40px; margin-bottom: 10px;">
        {{ t('message.gameBusiness.mail.propItem') }}:
        <Tag :value="getItemName(x.id)"/>
        {{ t('message.gameBusiness.mail.propCount') }}:
        <Tag :value="x.count"/>
        <template v-if="x.star != 0">{{ t('message.gameBusiness.goods.starLevel') }}:
          <Tag :value="x.star"/>
        </template>
      </div>
    </div>
    <template #footer>
      <Button severity="secondary" @click="cancel">{{ t('message.common.button.close') }}</Button>
    </template>
  </Drawer>
</template>
<style scoped>
.attachment-item {
  width: 100%;
  margin-bottom: 10px;
}
</style>
<script lang="ts" setup>
import {ref, onMounted} from "vue";

import {gameMailDetailGet} from '../../../../../api/gameMail';
import {systemEnumEnumDataListGet} from '../../../../../api/systemEnum';
import { gameAreaSelectStringPost } from "../../../../../api/gameArea";
import { gameGoodsSelectStringPost } from "../../../../../api/gameGoods";
import { auth } from '../../../../../utils/authFunction';
import commonFunction from "../../../../../utils/commonFunction.ts";
import {formatUnix} from "../../../../../utils/formatTime.ts";

import {parseRewardItems} from "../../../../../components/reward-items-editor/rewardItems.ts";
import {MAX_SELECT_SIZE} from '../../../../../constants/pagination.ts';
const {getEnumDesc} = commonFunction();
// eslint-disable-next-line @typescript-eslint/naming-convention -- TODO(命名治理): 存量 PascalCase 命名（枚举映射表/C# 风格函数式命名），待配套治理 issue 改名
const getEnumMailTypeData_Index = ref<any>([]);
const getGoodsList = ref<any>([]);
const formInfo = ref<any>({});
// Area list cache
const areaList = ref<any>([]);
const isShowDrawer = ref(false);
const isEditor = ref(false);

// Open dialog
const openDialog = async (row: any) => {
  if (!row?.id) return;
  formInfo.value = {};
  try {
    // 详情打开前实时调用后端鉴权接口，确保跨应用或撤权时立即拦截且不展示陈旧表格数据。
    const res = await gameMailDetailGet({ id: row.id });
    const detail = res.data?.data;
    if (!detail) return;
    formInfo.value = {
      ...detail,
      attachmentsJson: parseRewardItems(detail.attachmentsJson),
    };
  } catch {
    isShowDrawer.value = false;
    formInfo.value = {};
    return;
  }

  const optionTasks: Promise<void>[] = [];
  if (auth('gameAreaEntity:SelectString')) optionTasks.push(getAreaList());
  if (auth('gameGoodsEntity:selectString')) optionTasks.push(loadGoodsList());
  if (optionTasks.length > 0) {
    await Promise.all(optionTasks).catch(() => undefined);
  }
  isShowDrawer.value = true;
};

// Get area name
const getAreaName = (areaId: number) => {
  for (let i = 0; i < areaList.value.length; i++) {
    const item = areaList.value[i];
    if (item.id == areaId) {
      return item.value;
    }
  }
  return areaId;
};
// Get item name
const getItemName = (id: number) => {
  const goodItem = getGoodsList.value.filter((x: any) => x.id == id);
  if (goodItem.length > 0) {
    return goodItem[0].value;
  }
  return String(id);
};

const getAreaList = async () => {
  const res = await gameAreaSelectStringPost({pageSize: MAX_SELECT_SIZE});
  areaList.value = res.data.data ?? [];
};

const loadGoodsList = async () => {
  getGoodsList.value = (await gameGoodsSelectStringPost({pageSize: MAX_SELECT_SIZE})).data.data ?? [];
}

// Cancel
const cancel = () => {
  isShowDrawer.value = false;
  formInfo.value = {};
};

// On mounted
onMounted(async () => {
  getEnumMailTypeData_Index.value =
      (await systemEnumEnumDataListGet({ EnumName: "GameMailType" })).data
          .data ?? [];
});

// Expose to parent
defineExpose({openDialog, isEditor});
</script>
