<script setup>
import { ref, computed, onMounted, watch, h } from 'vue'
import { useRouter } from 'vue-router'
import { NTag, NButton, useMessage, useDialog } from 'naive-ui'
import { useAuthStore } from '../stores/auth'
import api, { errMsg, getAll } from '../api'
import { fmt, fmtSize, fileKind, iconBtn, thUnit, nameCell } from '../utils'
import PreviewModal from '../components/PreviewModal.vue'
import { useDicts } from '../stores/dicts'
import TableTools from '../components/TableTools.vue'
import Pager from '../components/Pager.vue'
import UploadBtn from '../components/UploadBtn.vue'
import DropZone from '../components/DropZone.vue'
import { usePager } from '../composables/usePager'

const router = useRouter()
const message = useMessage()
const auth = useAuthStore()
const dialog = useDialog()
const rows = ref([])
const q = ref('')
const type = ref('')
// 合同类型走全站字典
const dicts = useDicts()
const TYPES = computed(() => dicts.names('ContractType'))
const previewRef = ref(null)

function filterParams() {
  const params = {}
  if (q.value) params.q = q.value
  if (type.value) params.type = type.value
  return params
}
const total = ref(0)
async function load(resetPage = true) {
  if (resetPage !== false) pager.reset()
  const { data } = await api.get('/contracts', { params: { ...filterParams(), page: pager.page.value, pageSize: pager.pageSize.value } })
  rows.value = data.rows
  total.value = data.total
}
async function fetchAllRows() { return await getAll('/contracts', filterParams()) }
onMounted(() => { load() })

const showForm = ref(false)
const cf = ref({})
function openCreate() {
  cf.value = { no: '', name: '', type: '单项合同', partyA: '', amount: null, amountNote: '', signDate: null, status: '履行中' }
  showForm.value = true
}
// 编辑/删除不在列表里操作：统一进合同详情页（点行进入）。
async function save() {
  if (!cf.value.name) { message.warning('请填写合同名称'); return }
  try {
    const { data } = await api.post('/contracts', { ...cf.value, no: (cf.value.no || '').trim() || null })
    message.success('已保存，合同编号 ' + data.no)
    showForm.value = false
    load()
  } catch (e) { message.error(errMsg(e)) }
}

// 合同文件（扫描件 / 电子版）
const showFiles = ref(false)
const filesContract = ref(null)
const files = ref([])
async function openFiles(r) {
  filesContract.value = r
  showFiles.value = true
  await loadFiles()
}
async function loadFiles() {
  const { data } = await api.get(`/contracts/${filesContract.value.id}/files`)
  files.value = data
}
async function uploadContractFile(file, onProgress) {
  const fd = new FormData()
  fd.append('file', file)
  await api.post(`/contracts/${filesContract.value.id}/files`, fd, { onUploadProgress: (e) => { if (e.total) onProgress(Math.round(e.loaded / e.total * 100)) } })
}
async function onContractFilesDone() { await loadFiles(); load() }
async function downloadContractFile(f) {
  const { data } = await api.get(`/contracts/${filesContract.value.id}/files/${f.id}/download`, { responseType: 'blob' })
  const a = document.createElement('a')
  a.href = URL.createObjectURL(data)
  a.download = f.fileName
  a.click()
  setTimeout(() => URL.revokeObjectURL(a.href), 800)
}
function delContractFile(f) {
  dialog.warning({ title: '删除文件', content: `确定删除「${f.fileName}」？`, positiveText: '删除', negativeText: '取消',
    onPositiveClick: async () => { await api.delete(`/contracts/${filesContract.value.id}/files/${f.id}`); message.success('已删除'); await loadFiles(); load() } })
}

const pager = usePager()
const pagedRows = computed(() => rows.value)
watch([pager.page, pager.pageSize], () => load(false))

const ALL_COLUMNS = [
  { title: '合同编号', key: 'no', width: 160, render: (r) => h('span', { class: 'num faint' }, r.no) },
  { title: '合同名称', key: 'name', render: (r) => h('div', [h('div', { class: 'pname' }, [nameCell(r.name)]), h('div', { class: 'psub' }, r.partyA || '')]) },
  { title: '类型', key: 'type', width: 100, render: (r) => h(NTag, { size: 'small', bordered: false, type: r.type === '框架合同' ? 'info' : r.type === '补充协议' ? 'warning' : 'default' }, () => r.type) },
  { title: thUnit('合同金额'), titleText: '合同金额（元）', key: 'amount', width: 160, align: 'right', exportValue: (r) => r.amount == null ? '按实结算' : r.amount, render: (r) => h('span', { class: 'num', style: 'font-weight:650' }, r.amount == null ? '按实结算' : fmt(r.amount)) },
  { title: '签订日期', key: 'signDate', width: 110, render: (r) => r.signDate || '—' },
  { title: '关联项目', key: 'projects', exportValue: (r) => (r.projects || []).join('、'), render: (r) => r.projectCount ? nameCell(r.projects.join('、')) : h('span', { class: 'faint small' }, '未关联') },
  { title: '合同文件', key: 'files', width: 110, exportValue: (r) => r.fileCount || 0, render: (r) => h('div', { style: 'display:flex;align-items:center;gap:7px' }, [iconBtn('clip', 'violet', '合同文件', () => openFiles(r)), h('span', { class: 'small mut' }, r.fileCount ? `${r.fileCount} 个` : '无')]) },
  { title: '状态', key: 'status', width: 90, render: (r) => r.status || '—' },
  { title: '创建', key: 'createdAt', width: 132, exportValue: (r) => (r.createdAt || '').slice(0, 10) + (r.createdBy ? ' ' + r.createdBy : ''), render: (r) => h('div', [h('div', { class: 'num mut' }, (r.createdAt || '').slice(0, 10) || '—'), h('div', { class: 'psub' }, r.createdBy || '')]) }
]
const visibleKeys = ref(ALL_COLUMNS.map(c => c.key))
const columns = computed(() => ALL_COLUMNS.filter(c => visibleKeys.value.includes(c.key)))
</script>

<template>
  <div>
    <div class="card" style="padding:14px 18px">
      <div style="display:flex;gap:10px;align-items:center;flex-wrap:wrap">
        <n-input v-model:value="q" placeholder="搜索合同名称 / 编号 / 甲方" style="width:280px" clearable @update:value="load" />
        <n-select v-model:value="type" :options="[{label:'全部类型',value:''},...TYPES.map(t=>({label:t,value:t}))]" style="width:140px" @update:value="load" />
        <div style="flex:1"></div>
        <span class="small faint">合同与项目为多对多：框架合同可挂多个项目，一个项目可挂主合同 + 补充协议</span>
        <n-button v-if="auth.hasPerm('contract:create')" type="primary" @click="openCreate">+ 新建合同</n-button>
      </div>
    </div>
    <div class="card" style="padding:6px 10px;position:relative">
      <div style="position:absolute;top:13px;right:14px;z-index:6">
        <TableTools export-perm="contract:export" v-model="visibleKeys" :cols="ALL_COLUMNS" :rows="rows" :fetch-all="fetchAllRows" filename="合同台账" storage-key="contracts" />
      </div>
      <n-data-table table-layout="fixed" :columns="columns" :data="pagedRows" :bordered="false" :pagination="false"
        :row-props="(row) => ({ style: 'cursor:pointer', onClick: () => router.push('/contracts/' + row.id) })" />
      <Pager v-model:page="pager.page.value" v-model:page-size="pager.pageSize.value" :total="total" />
      <div v-if="!rows.length" class="faint" style="text-align:center;padding:26px">暂无合同</div>
    </div>

    <!-- 新建合同：抽屉（编辑在合同详情页里） -->
    <n-drawer :mask-closable="false" v-model:show="showForm" :width="560" placement="right">
      <n-drawer-content title="新建合同" closable>
        <n-form label-placement="top">
          <n-grid :cols="2" :x-gap="12">
            <n-form-item-gi label="合同编号"><n-input v-model:value="cf.no" placeholder="留空自动生成 HT-年份-序号" /></n-form-item-gi>
            <n-form-item-gi label="合同类型"><n-select v-model:value="cf.type" :options="TYPES.map(t=>({label:t,value:t}))" /></n-form-item-gi>
          </n-grid>
          <n-form-item label="合同名称 *"><n-input v-model:value="cf.name" /></n-form-item>
          <n-grid :cols="2" :x-gap="12">
            <n-form-item-gi label="甲方（委托方）"><n-input v-model:value="cf.partyA" /></n-form-item-gi>
            <n-form-item-gi label="签订日期"><n-date-picker fast-year-select fast-month-select v-model:formatted-value="cf.signDate" value-format="yyyy-MM-dd" type="date" clearable style="width:100%" /></n-form-item-gi>
            <n-form-item-gi label="合同金额（元）"><n-input-number v-model:value="cf.amount" :min="0" clearable style="width:100%" placeholder="框架合同可留空"  :precision="2"/></n-form-item-gi>
            <n-form-item-gi label="金额备注"><n-input v-model:value="cf.amountNote" placeholder="如：按实结算" /></n-form-item-gi>
            <n-form-item-gi label="状态"><n-select v-model:value="cf.status" :options="['履行中','已完成','已终止'].map(t=>({label:t,value:t}))" /></n-form-item-gi>
          </n-grid>
        </n-form>
        <p class="small faint">合同文件（扫描件/电子版）在列表「合同文件」列上传，支持 PDF、图片在线预览。</p>
        <template #footer>
          <div style="display:flex;justify-content:flex-end;gap:10px">
            <n-button @click="showForm = false">取消</n-button>
            <n-button type="primary" @click="save">保存</n-button>
          </div>
        </template>
      </n-drawer-content>
    </n-drawer>

    <!-- 合同文件 -->
    <n-drawer :mask-closable="false" v-model:show="showFiles" :width="560" placement="right">
      <n-drawer-content :title="'合同文件 · ' + (filesContract?.name || '')" closable>
        <DropZone multiple hint="松开上传合同文件" :upload="uploadContractFile" @done="onContractFilesDone">
        <div style="display:flex;align-items:center;margin-bottom:12px">
          <span class="small mut">{{ files.length }} 个文件（合同扫描件、电子版等）</span>
          <div style="flex:1"></div>
          <UploadBtn label="上传文件（可多选）" type="primary" multiple :upload="uploadContractFile" @done="onContractFilesDone" />
        </div>
        <div v-for="f in files" :key="f.id" style="display:flex;gap:8px;align-items:center;padding:9px 0;border-bottom:1px solid var(--line-soft)">
          <div style="flex:1;min-width:0">
            <div style="font-size:13.5px">{{ f.fileName }}</div>
            <div class="psub">{{ fmtSize(f.sizeBytes) }} · {{ String(f.uploadedAt).slice(0, 10) }} · {{ f.uploadedBy || '' }}</div>
          </div>
          <button class="icbtn b-blue" title="预览" @click="previewRef.open(`/contracts/${filesContract.id}/files/${f.id}/download`, f.fileName)"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M1 12s4-8 11-8 11 8 11 8-4 8-11 8-11-8-11-8z"/><circle cx="12" cy="12" r="3"/></svg></button>
          <button class="icbtn b-slate" title="下载" @click="downloadContractFile(f)"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4"/><polyline points="7 10 12 15 17 10"/><line x1="12" y1="15" x2="12" y2="3"/></svg></button>
          <button class="icbtn b-red" title="删除" @click="delContractFile(f)"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><polyline points="3 6 5 6 21 6"/><path d="M19 6v14a2 2 0 0 1-2 2H7a2 2 0 0 1-2-2V6m3 0V4a2 2 0 0 1 2-2h4a2 2 0 0 1 2 2v2"/></svg></button>
        </div>
        <div v-if="!files.length" class="faint" style="text-align:center;padding:26px">暂无文件，把文件拖到这里或点右上角上传合同扫描件</div>
        </DropZone>
      </n-drawer-content>
    </n-drawer>

    <PreviewModal ref="previewRef" />
  </div>
</template>
