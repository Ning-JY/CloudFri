<script setup>
// 成员证件档案（人员详情页内）：增删改 + 扫描件上传/预览/下载，编辑受 member:manage 控制。
import { ref, onMounted, h } from 'vue'
import { NTag, useMessage, useDialog } from 'naive-ui'
import api, { errMsg } from '../api'
import { iconBtn, fmtSize } from '../utils'
import { useAuthStore } from '../stores/auth'
import { useDicts } from '../stores/dicts'
import UploadBtn from './UploadBtn.vue'
import PreviewModal from './PreviewModal.vue'

const props = defineProps({ memberId: { type: Number, required: true } })
const emit = defineEmits(['changed'])
const message = useMessage()
const dialog = useDialog()
const auth = useAuthStore()
const dictStore = useDicts()
const previewRef = ref(null)
const certs = ref([])

async function loadCerts() {
  const { data } = await api.get(`/members/${props.memberId}/certs`)
  certs.value = data
}
onMounted(loadCerts)

// 到期状态：长期 / 已过期 / 剩 N 天（90 天内）
function expiryInfo(r) {
  if (!r.expiryDate) return { tag: '长期', type: 'default' }
  const today = new Date(); today.setHours(0, 0, 0, 0)
  const days = Math.round((new Date(r.expiryDate + 'T00:00:00') - today) / 86400000)
  if (days < 0) return { tag: '已过期', type: 'error' }
  if (days <= 90) return { tag: `剩 ${days} 天`, type: 'warning' }
  return { tag: '', type: 'default' }
}
const showCertForm = ref(false)
const cf = ref({})
function openCert(c) {
  cf.value = c
    ? { id: c.id, category: c.category, name: c.name, certNo: c.certNo || '', issueDate: c.issueDate, expiryDate: c.expiryDate, remark: c.remark || '' }
    : { category: '执业资格证', name: '', certNo: '', issueDate: null, expiryDate: null, remark: '' }
  showCertForm.value = true
}
async function saveCert() {
  if (!cf.value.name || !cf.value.name.trim()) { message.warning('请填写证件名称'); return }
  try {
    const body = { category: cf.value.category, name: cf.value.name, certNo: cf.value.certNo || null, issueDate: cf.value.issueDate || null, expiryDate: cf.value.expiryDate || null, remark: cf.value.remark || null }
    if (cf.value.id) await api.put(`/members/${props.memberId}/certs/${cf.value.id}`, body)
    else await api.post(`/members/${props.memberId}/certs`, body)
    message.success('已保存'); showCertForm.value = false
    await loadCerts(); emit('changed')
  } catch (e) { message.error(errMsg(e)) }
}
function delCert(c) {
  dialog.warning({
    title: '删除证件', content: `删除「${c.name}」？扫描件文件也会一并删除。`, positiveText: '删除', negativeText: '取消',
    onPositiveClick: async () => {
      try {
        await api.delete(`/members/${props.memberId}/certs/${c.id}`)
        message.success('已删除'); await loadCerts(); emit('changed')
      } catch (e) { message.error(errMsg(e)) }
    }
  })
}
async function uploadCertFile(cert, file, onProgress) {
  const fd = new FormData()
  fd.append('file', file)
  const { data } = await api.post(`/members/${props.memberId}/certs/${cert.id}/file`, fd,
    { onUploadProgress: (e) => { if (e.total) onProgress(Math.round(e.loaded / e.total * 100)) } })
  return data
}
async function downloadCert(cert) {
  try {
    const { data } = await api.get(`/members/${props.memberId}/certs/${cert.id}/file/download`, { responseType: 'blob' })
    const a = document.createElement('a')
    a.href = URL.createObjectURL(data)
    a.download = cert.fileName || 'cert'
    a.click()
    URL.revokeObjectURL(a.href)
  } catch (e) { message.error(errMsg(e)) }
}
const CERT_COLUMNS = [
  { title: '类别', key: 'category', width: 88, render: (r) => h(NTag, { size: 'small', bordered: false, type: 'info' }, () => r.category) },
  { title: '证件名称', key: 'name', width: 176, render: (r) => h('div', [
      h('div', { title: r.name, style: 'font-weight:600;white-space:nowrap;overflow:hidden;text-overflow:ellipsis' }, r.name),
      r.remark ? h('div', { class: 'psub', title: r.remark, style: 'white-space:nowrap;overflow:hidden;text-overflow:ellipsis' }, r.remark) : null
    ]) },
  { title: '证书编号', key: 'certNo', width: 124, ellipsis: { tooltip: true }, render: (r) => r.certNo || '—' },
  { title: '发证日期', key: 'issueDate', width: 96, render: (r) => h('span', { style: 'white-space:nowrap' }, r.issueDate || '—') },
  { title: '有效期至', key: 'expiryDate', width: 152, render: (r) => {
      const info = expiryInfo(r)
      return h('span', { style: 'display:inline-flex;align-items:center;gap:6px;white-space:nowrap' }, [
        h('span', { class: 'num' }, r.expiryDate || '长期'),
        info.tag && r.expiryDate ? h(NTag, { size: 'tiny', type: info.type, bordered: false }, () => info.tag) : null
      ])
    } },
  { title: '扫描件', key: 'fileName', width: 140, ellipsis: { tooltip: true }, render: (r) => r.fileName
      ? h('span', [r.fileName, h('span', { class: 'faint small' }, '（' + fmtSize(r.sizeBytes || 0) + '）')])
      : h('span', { class: 'faint' }, '未上传') },
  { title: '操作', key: 'act', width: 196, fixed: 'right', render: (r) => h('span', { style: 'display:inline-flex;align-items:center;gap:2px;white-space:nowrap' }, [
      r.fileName ? iconBtn('eye', 'blue', '预览', () => previewRef.value?.open(`/members/${props.memberId}/certs/${r.id}/file/download`, r.fileName)) : null,
      r.fileName ? iconBtn('download', 'green', '下载', () => downloadCert(r)) : null,
      auth.hasPerm('member:manage') ? h(UploadBtn, { size: 'tiny', ghost: true, silent: true, label: r.fileName ? '重传' : '上传', upload: (f, p) => uploadCertFile(r, f, p), onDone: () => loadCerts() }) : null,
      auth.hasPerm('member:manage') ? iconBtn('pencil', 'green', '编辑', () => openCert(r)) : null,
      auth.hasPerm('member:manage') ? iconBtn('trash', 'red', '删除', () => delCert(r)) : null
    ]) }
]
</script>

<template>
  <div>
    <div style="display:flex;align-items:center;margin-bottom:12px">
      <span class="small faint">有效期 90 天内标黄、已过期标红；无有效期视为长期</span>
      <div style="flex:1"></div>
      <n-button v-if="auth.hasPerm('member:manage')" type="primary" size="small" @click="openCert(null)">+ 新增证件</n-button>
    </div>
    <n-data-table table-layout="fixed" :columns="CERT_COLUMNS" :data="certs" :bordered="false" :pagination="false" :scroll-x="972" />
    <div v-if="!certs.length" class="faint small" style="padding:14px 0">暂无证件{{ auth.hasPerm('member:manage') ? '，点「新增证件」添加第一份' : '' }}</div>

    <n-modal :mask-closable="false" v-model:show="showCertForm" preset="card" :title="cf.id ? '编辑证件' : '新增证件'" style="width:520px;max-width:94vw;border-radius:16px">
      <n-form label-placement="top">
        <n-grid :cols="2" :x-gap="12">
          <n-form-item-gi label="类别"><n-select v-model:value="cf.category" :options="dictStore.options('CertCategory')" /></n-form-item-gi>
          <n-form-item-gi label="证书编号"><n-input v-model:value="cf.certNo" placeholder="如：建[造]……" /></n-form-item-gi>
        </n-grid>
        <n-form-item label="证件名称"><n-input v-model:value="cf.name" placeholder="如：一级造价工程师注册证书" /></n-form-item>
        <n-grid :cols="2" :x-gap="12">
          <n-form-item-gi label="发证日期"><n-date-picker fast-year-select fast-month-select v-model:formatted-value="cf.issueDate" value-format="yyyy-MM-dd" type="date" clearable style="width:100%" /></n-form-item-gi>
          <n-form-item-gi label="有效期至"><n-date-picker fast-year-select fast-month-select v-model:formatted-value="cf.expiryDate" value-format="yyyy-MM-dd" type="date" clearable style="width:100%" /></n-form-item-gi>
        </n-grid>
        <div class="small faint" style="margin:-6px 0 10px">有效期至留空 = 长期有效（如身份证、毕业证）</div>
        <n-form-item label="备注"><n-input v-model:value="cf.remark" type="textarea" :rows="2" placeholder="如：注册单位、继续教育情况等" /></n-form-item>
      </n-form>
      <template #footer><div style="display:flex;justify-content:flex-end;gap:10px">
        <n-button @click="showCertForm = false">取消</n-button><n-button type="primary" @click="saveCert">保存</n-button>
      </div></template>
    </n-modal>

    <PreviewModal ref="previewRef" />
  </div>
</template>
