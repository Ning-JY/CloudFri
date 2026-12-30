<script setup>
// 成员编辑弹窗（成员名单与人员详情共用同一组件）：基本信息 + 头像预设 + 部门多选/主部门。
import { ref, computed, watch } from 'vue'
import { useMessage } from 'naive-ui'
import api, { errMsg } from '../api'
import { avatarFor, AVATAR_PRESETS } from '../utils'

const props = defineProps({
  show: { type: Boolean, default: false },
  member: { type: Object, default: null }, // null = 新增
  departments: { type: Array, default: () => [] },
  nextSort: { type: Number, default: 1 }
})
const emit = defineEmits(['update:show', 'saved'])
const message = useMessage()
const mf = ref({})
const avatarTab = ref('M')

watch(() => props.show, (v) => {
  if (!v) return
  const m = props.member
  mf.value = m
    ? { ...m, departmentIds: (m.departments || []).map(d => d.id), primaryDepartmentId: (m.departments || []).find(d => d.isPrimary)?.id ?? null }
    : { name: '', gender: 'M', title: '', phone: '', remark: '', avatarPath: null, sort: props.nextSort, departmentIds: [], primaryDepartmentId: null }
  avatarTab.value = mf.value.gender === 'F' ? 'F' : 'M'
})

const deptOptions = computed(() => props.departments
  .filter(d => d.isActive || (mf.value.departmentIds || []).includes(d.id))
  .map(d => ({ label: (d.parentName ? d.parentName + ' / ' : '') + d.name + (d.isActive ? '' : '（已停用）'), value: d.id })))
const primaryOptions = computed(() => (mf.value.departmentIds || [])
  .map(id => props.departments.find(d => d.id === id)).filter(Boolean)
  .map(d => ({ label: d.name, value: d.id })))
function onDeptIdsChange(ids) {
  if (!ids || !ids.includes(mf.value.primaryDepartmentId)) mf.value.primaryDepartmentId = ids && ids.length ? ids[0] : null
}
async function save() {
  if (!mf.value.name || !mf.value.name.trim()) { message.warning('请填写姓名'); return }
  try {
    if (mf.value.id) await api.put('/members/' + mf.value.id, mf.value)
    else await api.post('/members', mf.value)
    message.success('已保存')
    emit('update:show', false)
    emit('saved')
  } catch (e) { message.error(errMsg(e)) }
}
</script>

<template>
  <n-modal :mask-closable="false" :show="show" @update:show="(v) => emit('update:show', v)"
    preset="card" :title="mf.id ? '编辑成员' : '新增成员'" style="width:560px;max-width:94vw;border-radius:16px">
    <n-form label-placement="top">
      <n-grid :cols="2" :x-gap="12">
        <n-form-item-gi label="姓名"><n-input v-model:value="mf.name" /></n-form-item-gi>
        <n-form-item-gi label="职务"><n-input v-model:value="mf.title" placeholder="如：部长 / 项目负责人" /></n-form-item-gi>
      </n-grid>
      <n-grid :cols="2" :x-gap="12">
        <n-form-item-gi label="性别"><n-select v-model:value="mf.gender" :options="[{label:'男',value:'M'},{label:'女',value:'F'}]" @update:value="(v) => { avatarTab = v }" /></n-form-item-gi>
        <n-form-item-gi label="排序"><n-input-number v-model:value="mf.sort" style="width:100%" /></n-form-item-gi>
      </n-grid>
      <n-form-item label="头像">
        <div style="width:100%">
          <div style="display:flex;align-items:center;gap:12px;margin-bottom:10px">
            <img :src="avatarFor({ id: mf.id ?? 0, gender: mf.gender, avatarPath: mf.avatarPath })" style="width:52px;height:52px;border-radius:50%;object-fit:cover;border:2px solid var(--line-soft)" />
            <div>
              <div class="small">{{ mf.avatarPath ? '已选择预设头像' : '默认头像（按名单顺序自动分配）' }}</div>
              <n-button size="tiny" quaternary @click="mf.avatarPath = null">恢复默认</n-button>
            </div>
            <div style="flex:1"></div>
            <n-tabs v-model:value="avatarTab" type="segment" size="small" style="width:150px">
              <n-tab name="M">男</n-tab>
              <n-tab name="F">女</n-tab>
            </n-tabs>
          </div>
          <div class="avatar-grid">
            <img v-for="url in AVATAR_PRESETS[avatarTab]" :key="url" :src="url" loading="lazy"
              :class="{ on: mf.avatarPath === url }" @click="mf.avatarPath = url" />
          </div>
        </div>
      </n-form-item>
      <n-form-item label="电话"><n-input v-model:value="mf.phone" /></n-form-item>
      <n-grid :cols="2" :x-gap="12">
        <n-form-item-gi label="所属部门（可多选）"><n-select v-model:value="mf.departmentIds" multiple clearable :options="deptOptions" placeholder="选择部门" @update:value="onDeptIdsChange" /></n-form-item-gi>
        <n-form-item-gi label="主部门"><n-select v-model:value="mf.primaryDepartmentId" :options="primaryOptions" :disabled="!mf.departmentIds || !mf.departmentIds.length" placeholder="从所属部门中选一个" /></n-form-item-gi>
      </n-grid>
      <n-form-item label="备注"><n-input v-model:value="mf.remark" type="textarea" :rows="3" placeholder="如：外聘专家 / 兼职配合等，可多行" /></n-form-item>
    </n-form>
    <template #footer><div style="display:flex;justify-content:flex-end;gap:10px">
      <n-button @click="emit('update:show', false)">取消</n-button><n-button type="primary" @click="save">保存</n-button>
    </div></template>
  </n-modal>
</template>
