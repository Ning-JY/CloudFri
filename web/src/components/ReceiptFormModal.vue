<script setup>
import { ref, watch, computed } from 'vue'
import { useMessage } from 'naive-ui'
import api, { errMsg, getAll } from '../api'
import { fmt, todayStr } from '../utils'
import UploadBtn from './UploadBtn.vue'
import PreviewModal from './PreviewModal.vue'

// 新增/编辑开票共用弹窗（收费台账、项目详情同一套流程）：
// 日期/发票号/开票单位/金额 → 选所属合同（必填，带出甲方为开票单位）→
// 合同关联项目多选 → 分摊要么都不填、要么都填且合计等于开票金额 → 经办人/备注。
// 用法：<ReceiptFormModal v-model:show :receipt="rowOrNull" :project-id="pidOrNull" @saved="reload" />
const props = defineProps({
  show: { type: Boolean, default: false },
  receipt: { type: Object, default: null },   // 有值=编辑，无值=新增
  projectId: { type: Number, default: null }  // 项目详情入口预选项目
})
const emit = defineEmits(['update:show', 'saved'])
const message = useMessage()
const f = ref({})
const contracts = ref([])
const contractProjects = ref([])
const selectedProjects = ref([])
const allocAmounts = ref({})
const invName = ref(null)
const previewRef = ref(null)
const isEdit = computed(() => !!props.receipt)
const pidOf = () => props.projectId ?? props.receipt?.projectId ?? selectedProjects.value[0]

const allocSum = computed(() => selectedProjects.value.reduce((n, pid) => n + (Number(allocAmounts.value[pid]) || 0), 0))
const anyFilled = computed(() => selectedProjects.value.some(pid => Number(allocAmounts.value[pid]) > 0))
const allFilled = computed(() => selectedProjects.value.length > 0 && selectedProjects.value.every(pid => Number(allocAmounts.value[pid]) > 0))
const allocState = computed(() => {
  if (!selectedProjects.value.length || !anyFilled.value) return { ok: true, text: '分摊都不填：整票只挂合同，项目详情仍关联这张票（分摊显示未填），之后可在编辑里补分摊' }
  if (!allFilled.value) return { ok: false, text: '分摊要么都不填，要么每个选中项目都填' }
  const diff = (f.value.amount || 0) - allocSum.value
  return Math.abs(diff) < 0.01
    ? { ok: true, text: `分摊合计 ${fmt(allocSum.value)} 元，与开票金额一致` }
    : { ok: false, text: `分摊合计 ${fmt(allocSum.value)} 元，与开票金额差 ${fmt(diff)} 元` }
})

async function loadContractProjects(contractId, keepSelection = false) {
  contractProjects.value = []
  if (!keepSelection) { selectedProjects.value = []; allocAmounts.value = {} }
  if (!contractId) return
  try {
    const { data } = await api.get('/contracts/' + contractId)
    contractProjects.value = data.projects || []
  } catch { /* 拉不到项目时保存会被后端校验拦下 */ }
}
async function onContractChange(cid) {
  const c = contracts.value.find(x => x.id === cid)
  if (c && !f.value.issuer) f.value.issuer = c.partyA || ''
  if (c && isEdit.value === false) f.value.issuer = c.partyA || f.value.issuer
  await loadContractProjects(cid)
  if (props.projectId && contractProjects.value.some(p => p.id === props.projectId))
    selectedProjects.value = [props.projectId]
}

watch(() => props.show, async (v) => {
  if (!v) return
  const r = props.receipt
  f.value = r ? {
    date: r.date, invoiceNo: r.invoiceNo || '', issuer: r.issuer || '', amount: r.amount,
    contractId: r.contractId ?? null, method: r.method || '银行转账',
    handler: r.handler || '', note: r.note || '',
    isReceived: !!r.isReceived, receivedDate: r.receivedDate || todayStr()
  } : {
    date: todayStr(), invoiceNo: '', issuer: '', amount: null, contractId: null,
    method: '银行转账', handler: '', note: '', isReceived: false, receivedDate: todayStr()
  }
  invName.value = r?.invoiceFileName || null
  selectedProjects.value = []
  allocAmounts.value = {}
  if (!contracts.value.length) { try { contracts.value = await getAll('/contracts') } catch {} }
  if (f.value.contractId) {
    await loadContractProjects(f.value.contractId, true)
    if (r?.allocations?.length) {
      selectedProjects.value = r.allocations.map(a => a.projectId)
      allocAmounts.value = Object.fromEntries(r.allocations.map(a => [a.projectId, a.amount]))
    } else if (props.projectId) selectedProjects.value = [props.projectId]
  }
})

// 发票文件（编辑时）：挂在本张票上，各分摊项目预览同一张
async function uploadInvoice(file, onProgress) {
  const fd = new FormData()
  fd.append('file', file)
  const { data } = await api.post(`/projects/${pidOf()}/receipts/${props.receipt.id}/invoice`, fd,
    { onUploadProgress: (e) => { if (e.total) onProgress(Math.round(e.loaded / e.total * 100)) } })
  return data
}
function onInvoiceDone(results) {
  invName.value = results?.[0]?.invoiceFileName || invName.value
  message.success('发票文件已上传')
  emit('saved')
}
function previewInvoice() {
  previewRef.value?.open(`/projects/${pidOf()}/receipts/${props.receipt.id}/invoice/download`, invName.value)
}
async function downloadInvoice() {
  const { data } = await api.get(`/projects/${pidOf()}/receipts/${props.receipt.id}/invoice/download`, { responseType: 'blob' })
  const a = document.createElement('a')
  a.href = URL.createObjectURL(data)
  a.download = invName.value || 'invoice'
  a.click()
  setTimeout(() => URL.revokeObjectURL(a.href), 800)
}
async function delInvoice() {
  try {
    await api.delete(`/projects/${pidOf()}/receipts/${props.receipt.id}/invoice`)
    invName.value = null
    message.success('发票文件已删除')
    emit('saved')
  } catch (e) { message.error(errMsg(e)) }
}

async function save() {
  if (!f.value.date || !f.value.amount) { message.warning('请填写开票日期和开票金额'); return }
  if (!f.value.contractId) { message.warning('请选择所属合同（不选合同不能开票）'); return }
  if (!allocState.value.ok) { message.warning(allocState.value.text); return }
  const allocations = selectedProjects.value.map(pid => ({
    projectId: pid,
    amount: anyFilled.value ? Number(allocAmounts.value[pid]) : null
  }))
  const payload = {
    date: f.value.date, amount: f.value.amount, method: f.value.method,
    handler: f.value.handler, note: f.value.note, contractId: f.value.contractId,
    invoiceNo: f.value.invoiceNo || null, issuer: f.value.issuer || null, allocations
  }
  try {
    if (isEdit.value) {
      await api.put(`/projects/${pidOf()}/receipts/${props.receipt.id}`, {
        ...payload, isReceived: f.value.isReceived,
        receivedDate: f.value.isReceived ? f.value.receivedDate : null
      })
      message.success('已保存修改')
    } else {
      const pid = props.projectId ?? selectedProjects.value[0] ?? contractProjects.value[0]?.id
      if (!pid) { message.warning('该合同未关联项目，请先在合同详情关联项目'); return }
      await api.post(`/projects/${pid}/receipts`, payload)
      message.success('开票已登记（待收款）')
    }
    emit('update:show', false)
    emit('saved')
  } catch (e) { message.error(errMsg(e)) }
}
</script>

<template>
  <n-modal :mask-closable="false" :show="show" @update:show="(v) => emit('update:show', v)" preset="card"
    :title="isEdit ? '编辑开票' : '新增开票'" style="width:640px;border-radius:16px">
    <n-form label-placement="top">
      <n-grid :cols="2" :x-gap="12">
        <n-form-item-gi label="开票日期"><n-date-picker fast-year-select fast-month-select v-model:formatted-value="f.date" value-format="yyyy-MM-dd" type="date" style="width:100%" /></n-form-item-gi>
        <n-form-item-gi label="发票号"><n-input v-model:value="f.invoiceNo" placeholder="发票号码（可后补）" /></n-form-item-gi>
        <n-form-item-gi label="开票单位"><n-input v-model:value="f.issuer" placeholder="选合同后自动带出甲方，可改" /></n-form-item-gi>
        <n-form-item-gi label="开票金额（元）"><n-input-number v-model:value="f.amount" :min="0" :precision="2" style="width:100%" /></n-form-item-gi>
      </n-grid>
      <n-form-item v-if="isEdit" label="发票文件">
        <div v-if="invName" style="display:flex;align-items:center;gap:8px;width:100%">
          <span class="small" style="flex:1;min-width:0;overflow:hidden;text-overflow:ellipsis;white-space:nowrap" :title="invName">{{ invName }}</span>
          <n-button size="small" @click="previewInvoice">预览</n-button>
          <n-button size="small" @click="downloadInvoice">下载</n-button>
          <n-button size="small" type="error" ghost @click="delInvoice">删除</n-button>
        </div>
        <UploadBtn v-else label="上传发票文件（PDF / 图片）" silent :upload="uploadInvoice" @done="onInvoiceDone" />
      </n-form-item>
      <n-form-item label="所属合同（必填）">
        <n-select v-model:value="f.contractId" filterable placeholder="选择合同（不选合同不能开票）"
          :options="contracts.map(c => ({ label: c.no + ' · ' + c.name, value: c.id }))"
          @update:value="onContractChange" />
      </n-form-item>
      <n-form-item label="关联项目（多选，只列该合同关联的项目）">
        <n-select v-model:value="selectedProjects" multiple filterable clearable
          :placeholder="f.contractId ? (contractProjects.length ? '选择分摊项目' : '该合同未关联项目') : '先选择合同'"
          :options="contractProjects.map(p => ({ label: p.code + ' · ' + p.name, value: p.id }))" />
      </n-form-item>
      <n-form-item v-if="selectedProjects.length" label="项目分摊（要么都不填，要么都填且合计等于开票金额）">
        <div style="width:100%">
          <div v-for="pid in selectedProjects" :key="pid" style="display:flex;gap:8px;align-items:center;margin-bottom:8px">
            <span class="small" style="flex:1;min-width:0;overflow:hidden;text-overflow:ellipsis;white-space:nowrap">
              {{ contractProjects.find(p => p.id === pid)?.name || ('项目 #' + pid) }}
            </span>
            <n-input-number v-model:value="allocAmounts[pid]" :min="0" :precision="2" placeholder="分摊金额（元）" style="width:190px" />
          </div>
          <div class="small" :style="{ color: allocState.ok ? 'var(--pri)' : '#c0392b' }">{{ allocState.text }}</div>
        </div>
      </n-form-item>
      <n-grid :cols="2" :x-gap="12">
        <n-form-item-gi label="方式"><n-select v-model:value="f.method" :options="['银行转账', '现金', '承兑汇票', '其他'].map(t => ({ label: t, value: t }))" /></n-form-item-gi>
        <n-form-item-gi label="经办人"><n-input v-model:value="f.handler" /></n-form-item-gi>
      </n-grid>
      <n-form-item label="备注"><n-input v-model:value="f.note" /></n-form-item>
      <n-grid v-if="isEdit" :cols="2" :x-gap="12">
        <n-form-item-gi label="收款状态">
          <n-select v-model:value="f.isReceived" :options="[{ label: '已开票 · 待收款', value: false }, { label: '已收款', value: true }]" />
        </n-form-item-gi>
        <n-form-item-gi v-if="f.isReceived" label="到账日期"><n-date-picker fast-year-select fast-month-select v-model:formatted-value="f.receivedDate" value-format="yyyy-MM-dd" type="date" style="width:100%" /></n-form-item-gi>
      </n-grid>
    </n-form>
    <template #footer>
      <div style="display:flex;justify-content:flex-end;gap:10px">
        <n-button @click="emit('update:show', false)">取消</n-button>
        <n-button type="primary" @click="save">{{ isEdit ? '保存' : '保存开票' }}</n-button>
      </div>
    </template>
  </n-modal>
  <PreviewModal ref="previewRef" />
</template>
