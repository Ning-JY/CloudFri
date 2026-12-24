<script setup>
import { ref, watch } from 'vue'
import { useMessage } from 'naive-ui'
import api, { errMsg, getAll } from '../api'
import { todayStr } from '../utils'
import UploadBtn from './UploadBtn.vue'
import PreviewModal from './PreviewModal.vue'
import AllocEditor from './AllocEditor.vue'

// 开票记录编辑弹窗（收费台账与项目详情共用同一组件，别再各写一套）：
// 改开票日期/发票号/金额/所属合同/方式/经办人/备注，以及收款状态与到账日期。
// 用法：<ReceiptEditModal v-model:show="showEdit" :receipt="row" :project-id="pid" :project-label="label" @saved="reload" />
const props = defineProps({
  show: { type: Boolean, default: false },
  receipt: { type: Object, default: null },
  projectId: { type: Number, default: null },
  projectLabel: { type: String, default: '' }
})
const emit = defineEmits(['update:show', 'saved'])
const message = useMessage()
const f = ref({})
const contracts = ref([])
const allProjects = ref([])
const allocations = ref([])
const previewRef = ref(null)
const invName = ref(null)
const pidOf = () => props.projectId ?? props.receipt?.projectId

watch(() => props.show, async (v) => {
  if (!v || !props.receipt) return
  const r = props.receipt
  f.value = {
    date: r.date, invoiceNo: r.invoiceNo || '', amount: r.amount,
    contractId: r.contractId ?? null, method: r.method || '银行转账',
    handler: r.handler || '', note: r.note || '',
    isReceived: !!r.isReceived, receivedDate: r.receivedDate || todayStr()
  }
  invName.value = r.invoiceFileName || null
  allocations.value = (r.allocations && r.allocations.length)
    ? r.allocations.map(a => ({ projectId: a.projectId, amount: a.amount }))
    : [{ projectId: r.projectId, amount: r.amount }]
  if (!allProjects.value.length) { try { allProjects.value = await getAll('/projects') } catch {} }
  contracts.value = []
  const pid = props.projectId ?? r.projectId
  if (pid) {
    try {
      const { data } = await api.get('/projects/' + pid)
      contracts.value = data.contracts || []
    } catch { /* 拉不到合同不阻塞编辑其他字段 */ }
  }
})

// 发票文件：挂在本条开票记录上（上传/替换/预览/下载/删除），走全站共用 UploadBtn 与 PreviewModal
async function uploadInvoice(file, onProgress) {
  const fd = new FormData()
  fd.append('file', file)
  const { data } = await api.post(`/projects/${pidOf()}/receipts/${props.receipt.id}/invoice`, fd, { onUploadProgress: (e) => { if (e.total) onProgress(Math.round(e.loaded / e.total * 100)) } })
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
  if (!f.value.date || !f.value.amount) { message.warning('请填写开票日期和金额'); return }
  const r = props.receipt
  const pid = props.projectId ?? r.projectId
  try {
    await api.put(`/projects/${pid}/receipts/${r.id}`, {
      date: f.value.date, amount: f.value.amount, method: f.value.method,
      handler: f.value.handler, note: f.value.note,
      contractId: f.value.contractId, invoiceNo: f.value.invoiceNo || null,
      isReceived: f.value.isReceived,
      receivedDate: f.value.isReceived ? f.value.receivedDate : null,
      allocations: allocations.value.filter(a => a.projectId && a.amount > 0)
    })
    message.success('已保存修改')
    emit('update:show', false)
    emit('saved')
  } catch (e) { message.error(errMsg(e)) }
}
</script>

<template>
  <n-modal :show="show" @update:show="(v) => emit('update:show', v)" preset="card" title="编辑开票" style="width:560px;border-radius:16px">
    <n-form label-placement="top">
      <n-form-item v-if="projectLabel" label="项目"><n-input :value="projectLabel" disabled /></n-form-item>
      <n-form-item label="开票日期"><n-date-picker fast-year-select fast-month-select v-model:formatted-value="f.date" value-format="yyyy-MM-dd" type="date" style="width:100%" /></n-form-item>
      <n-form-item label="发票号"><n-input v-model:value="f.invoiceNo" placeholder="发票号码" /></n-form-item>
      <n-form-item label="发票文件">
        <div v-if="invName" style="display:flex;align-items:center;gap:8px;width:100%">
          <span class="small" style="flex:1;min-width:0;overflow:hidden;text-overflow:ellipsis;white-space:nowrap" :title="invName">{{ invName }}</span>
          <n-button size="small" @click="previewInvoice">预览</n-button>
          <n-button size="small" @click="downloadInvoice">下载</n-button>
          <n-button size="small" type="error" ghost @click="delInvoice">删除</n-button>
        </div>
        <UploadBtn v-else label="上传发票文件（PDF / 图片）" silent :upload="uploadInvoice" @done="onInvoiceDone" />
      </n-form-item>
      <n-form-item label="金额（元）"><n-input-number v-model:value="f.amount" :min="0" style="width:100%"  :precision="2"/></n-form-item>
      <n-form-item label="项目分摊（一张票可分摊多个项目，合计须等于整票金额）">
        <AllocEditor v-model="allocations" :projects="allProjects" :total="f.amount" />
      </n-form-item>
      <n-form-item label="所属合同（可选）">
        <n-select v-model:value="f.contractId" clearable :options="contracts.map(c => ({ label: c.no + ' · ' + c.name, value: c.id }))" placeholder="未指定合同" />
      </n-form-item>
      <n-grid :cols="2" :x-gap="12">
        <n-form-item-gi label="方式"><n-select v-model:value="f.method" :options="['银行转账', '现金', '承兑汇票', '其他'].map(t => ({ label: t, value: t }))" /></n-form-item-gi>
        <n-form-item-gi label="经办人"><n-input v-model:value="f.handler" /></n-form-item-gi>
      </n-grid>
      <n-form-item label="备注"><n-input v-model:value="f.note" type="textarea" :rows="2" /></n-form-item>
      <n-grid :cols="2" :x-gap="12">
        <n-form-item-gi label="收款状态">
          <n-select v-model:value="f.isReceived" :options="[{ label: '已开票 · 待收款', value: false }, { label: '已收款', value: true }]" />
        </n-form-item-gi>
        <n-form-item-gi v-if="f.isReceived" label="到账日期"><n-date-picker fast-year-select fast-month-select v-model:formatted-value="f.receivedDate" value-format="yyyy-MM-dd" type="date" style="width:100%" /></n-form-item-gi>
      </n-grid>
    </n-form>
    <template #footer>
      <div style="display:flex;justify-content:flex-end;gap:10px">
        <n-button @click="emit('update:show', false)">取消</n-button>
        <n-button type="primary" @click="save">保存</n-button>
      </div>
    </template>
  </n-modal>
  <PreviewModal ref="previewRef" />
</template>
