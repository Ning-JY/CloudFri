<script setup>
import { ref, computed, onMounted, watch, h } from 'vue'
import { useRouter } from 'vue-router'
import { NTag, useMessage } from 'naive-ui'
import api, { errMsg, getAll } from '../api'
import { fmt, statusType, todayStr, iconBtn, thUnit, nameCell } from '../utils'
import TableTools from '../components/TableTools.vue'
import ReceiptEditModal from '../components/ReceiptEditModal.vue'
import PreviewModal from '../components/PreviewModal.vue'
import Pager from '../components/Pager.vue'
import { usePager } from '../composables/usePager'

const pagerMain = usePager()
const pagerRec = usePager()
const pagedRows = computed(() => rows.value)
const pagedRecRows = computed(() => recRows.value)

const router = useRouter()
const message = useMessage()
const rows = ref([])
const totals = ref({ feeTotal: 0, receivedTotal: 0, invoicedTotal: 0, projectCount: 0 })
const totalMain = ref(0)
const invoicedTotal = computed(() => totals.value.invoicedTotal || 0)
const allContracts = ref([])

async function load(resetPage = true) {
  if (resetPage !== false) pagerMain.reset()
  const { data } = await api.get('/fees', { params: { page: pagerMain.page.value, pageSize: pagerMain.pageSize.value } })
  rows.value = data.rows
  totals.value = data.totals
  totalMain.value = data.total
  loadReceipts(resetPage)
}
const allProjects = ref([])
onMounted(async () => {
  allContracts.value = await getAll('/contracts')
  allProjects.value = await getAll('/projects')
  load()
})
watch([pagerMain.page, pagerMain.pageSize], () => load(false))
watch([pagerRec.page, pagerRec.pageSize], () => loadReceipts(false))

// 开票与收款明细多维查看：按项目 / 按合同 / 关键词筛选（v1.1 两段式：开票在前、确认收款在后）
const recRows = ref([])
const recTotal = ref(0)
const recReceived = ref(0)
const recCount = ref(0)
const fProject = ref(null)
const fContract = ref(null)
const fQ = ref('')
function recFilterParams() {
  const params = {}
  if (fProject.value) params.projectId = fProject.value
  if (fContract.value) params.contractId = fContract.value
  if (fQ.value) params.q = fQ.value
  return params
}
async function loadReceipts(resetPage = true) {
  if (resetPage !== false) pagerRec.reset()
  const { data } = await api.get('/fees/receipts', { params: { ...recFilterParams(), page: pagerRec.page.value, pageSize: pagerRec.pageSize.value } })
  recRows.value = data.rows
  recTotal.value = data.total
  recReceived.value = data.receivedTotal || 0
  recCount.value = data.count
}
async function fetchAllMain() { return await getAll('/fees') }
async function fetchAllRec() { return await getAll('/fees/receipts', recFilterParams()) }
// 确认收款（与项目/合同详情同一接口与弹窗口径，这里用行内日期=今天快速确认，改日期去项目详情）
async function confirmReceipt(r) {
  try {
    await api.post(`/projects/${r.projectId}/receipts/${r.id}/confirm`, { receivedDate: todayStr() })
    message.success('已确认收款（到账日期为今天，如需改日期请到项目详情）')
    load()
  } catch (e) { message.error(errMsg(e)) }
}
const recStatusText = (r) => r.isReceived ? '已收款 · ' + (r.receivedDate || '') : '已开票 · 待收款'
const previewRef = ref(null)
// 编辑开票（与项目详情共用 ReceiptEditModal 组件）
const showRecEdit = ref(false)
const editRow = ref(null)
function openRecEdit(r) { editRow.value = r; showRecEdit.value = true }
const REC_COLUMNS = [
  { title: '开票日期', key: 'date', width: 102 },
  { title: '发票号', key: 'invoiceNo', width: 120, ellipsis: { tooltip: true }, render: (r) => r.invoiceNo || h('span', { class: 'faint' }, '—') },
  { title: '发票文件', key: 'invoiceFile', width: 72, exportValue: (r) => r.invoiceFileName || '', render: (r) => r.invoiceFileName ? iconBtn('clip', 'violet', '预览发票：' + r.invoiceFileName, () => previewRef.value?.open(`/projects/${r.projectId}/receipts/${r.id}/invoice/download`, r.invoiceFileName)) : h('span', { class: 'faint' }, '—') },
  { title: '项目', key: 'projectName', exportValue: (r) => r.projectCode + ' ' + r.projectName, render: (r) => h('div', { style: 'display:flex;gap:4px;min-width:0;align-items:baseline' }, [h('span', { class: 'num faint', style: 'flex:none' }, r.projectCode), h('div', { style: 'flex:1;min-width:0' }, [nameCell(r.projectName)])]) },
  { title: '所属合同', key: 'contractNo', width: 130, render: (r) => r.contractNo ? h('span', { title: r.contractName || '' }, r.contractNo) : h('span', { class: 'faint' }, '未指定') },
  { title: thUnit('金额'), titleText: '金额（元）', key: 'amount', align: 'right', render: (r) => fmt(r.amount) },
  { title: '状态', key: 'isReceived', width: 148, exportValue: recStatusText, render: (r) => r.isReceived
      ? h(NTag, { size: 'small', type: 'success', bordered: false }, () => recStatusText(r))
      : h(NTag, { size: 'small', type: 'warning', bordered: false }, () => recStatusText(r)) },
  { title: '备注', key: 'note', ellipsis: { tooltip: true } },
  { title: '', key: 'act', width: 76, exportValue: () => '', render: (r) => h('div', { style: 'display:flex' }, [
      iconBtn('pencil', 'green', '编辑', () => openRecEdit(r)),
      r.isReceived ? null : iconBtn('check', 'blue', '确认收款（今天到账）', () => confirmReceipt(r))
    ]) }
]
const recVisibleKeys = ref(REC_COLUMNS.map(c => c.key))
const recColumns = computed(() => REC_COLUMNS.filter(c => recVisibleKeys.value.includes(c.key)))

// 新增开票（直接在本页登记，不必进项目详情；选项目后可指定该项目关联的合同）
const showAdd = ref(false)
const rf = ref({ projectId: null, contractId: null, date: todayStr(), amount: null, method: '银行转账', handler: '', note: '', invoiceNo: '' })
const rfContracts = ref([])
function openAdd() {
  rf.value = { projectId: null, contractId: null, date: todayStr(), amount: null, method: '银行转账', handler: '', note: '', invoiceNo: '' }
  rfContracts.value = []
  showAdd.value = true
}
async function onRfProject(pid) {
  rf.value.contractId = null
  rfContracts.value = []
  if (!pid) return
  try {
    const { data } = await api.get('/projects/' + pid)
    rfContracts.value = data.contracts || []
  } catch { /* 拉不到合同时不阻塞登记 */ }
}
async function addReceipt() {
  if (!rf.value.projectId) { message.warning('请选择项目'); return }
  if (!rf.value.date || !rf.value.amount) { message.warning('请填写开票日期和金额'); return }
  try {
    await api.post(`/projects/${rf.value.projectId}/receipts`, {
      date: rf.value.date, amount: rf.value.amount, method: rf.value.method, handler: rf.value.handler, note: rf.value.note, contractId: rf.value.contractId, invoiceNo: rf.value.invoiceNo || null
    })
    message.success('开票已登记（待收款）')
    showAdd.value = false
    load()
  } catch (e) { message.error(errMsg(e)) }
}

const ALL_COLUMNS = [
  { title: '编号', key: 'code', width: 118, render: (r) => h('span', { class: 'num faint' }, r.code) },
  { title: '项目名称', key: 'name', render: (r) => h('div', [h('div', { class: 'pname' }, [nameCell(r.name)]), h('div', { class: 'psub' }, r.client)]) },
  { title: '状态', key: 'status', width: 96, render: (r) => h(NTag, { size: 'small', type: statusType(r.status), bordered: false }, () => r.status) },
  { title: thUnit('应收'), titleText: '应收（元）', key: 'fee', width: 135, align: 'right', render: (r) => h('span', { class: 'num' }, fmt(r.fee)) },
  { title: thUnit('已开票'), titleText: '已开票（元）', key: 'invoiced', width: 135, align: 'right', render: (r) => h('span', { class: 'num' }, fmt(r.invoiced)) },
  { title: thUnit('已收'), titleText: '已收（元）', key: 'received', width: 135, align: 'right', render: (r) => h('span', { class: 'num' }, fmt(r.received)) },
  { title: thUnit('待收'), titleText: '待收（元）', key: 'left', width: 135, align: 'right', exportValue: (r) => Math.max(r.fee - r.received, 0), render: (r) => h('span', { class: 'num' + (r.fee - r.received > 0 ? ' neg' : '') }, fmt(Math.max(r.fee - r.received, 0))) },
  { title: '收款进度', key: 'pct', width: 150, exportValue: (r) => (r.fee > 0 ? Math.min(100, Math.round(r.received / r.fee * 100)) : 0) + '%', render: (r) => {
      const pct = r.fee > 0 ? Math.min(100, Math.round(r.received / r.fee * 100)) : 0
      return h('div', { style: 'display:flex;align-items:center;gap:8px' }, [
        h('div', { style: 'flex:1;height:7px;border-radius:99px;background:#e9efeb;overflow:hidden' }, [
          h('div', { style: `height:100%;width:${pct}%;background:var(--pri);border-radius:99px` })
        ]),
        h('span', { class: 'small num' }, pct + '%')
      ])
    } },
  { title: '最近开票', key: 'lastReceiptDate', width: 135, render: (r) => r.lastReceiptDate || '—' },
  { title: '开票笔数', key: 'receiptCount', width: 76, align: 'right' }
]
const visibleKeys = ref(ALL_COLUMNS.map(c => c.key))
const columns = computed(() => ALL_COLUMNS.filter(c => visibleKeys.value.includes(c.key)))
</script>

<template>
  <div>
    <div class="card sumstrip" style="padding:0">
      <div class="cell"><div class="lb">项目数</div><div class="vl num">{{ totals.projectCount }} <small>个</small></div></div>
      <div class="cell"><div class="lb">咨询费应收合计</div><div class="vl num">{{ fmt(totals.feeTotal) }} <small>元</small></div></div>
      <div class="cell"><div class="lb">已开票合计</div><div class="vl num">{{ fmt(invoicedTotal) }} <small>元</small></div></div>
      <div class="cell"><div class="lb">已收合计</div><div class="vl num">{{ fmt(totals.receivedTotal) }} <small>元</small></div></div>
      <div class="cell"><div class="lb">待收合计</div><div class="vl num neg">{{ fmt(Math.max(totals.feeTotal - totals.receivedTotal, 0)) }} <small>元</small></div></div>
    </div>
    <div class="card" style="padding:14px 18px">
      <div style="display:flex;gap:10px;align-items:center">
        <b style="font-size:14.5px">项目收费明细</b>
        <div style="flex:1"></div>
        <TableTools v-model="visibleKeys" :cols="ALL_COLUMNS" :rows="rows" :fetch-all="fetchAllMain" filename="项目收费明细" storage-key="fees-main" />
        <n-button type="primary" @click="openAdd">+ 新增开票</n-button>
      </div>
    </div>
    <div class="card" style="padding:6px 10px">
      <n-data-table :columns="columns" :data="pagedRows" :bordered="false" :scroll-x="1060" :pagination="false"
        :row-props="(row) => ({ style: 'cursor:pointer', onClick: () => router.push('/projects/' + row.id) })" />
      <Pager v-model:page="pagerMain.page.value" v-model:page-size="pagerMain.pageSize.value" :total="totalMain" />
      <div v-if="!rows.length" class="faint" style="text-align:center;padding:26px">暂无项目收费数据</div>
      <p class="small faint" style="padding:6px 10px">点右上角「新增开票」直接登记；点击任意行进入项目详情查看开票与收款记录。</p>
    </div>

    <div class="card" style="padding:14px 18px">
      <div style="display:flex;gap:10px;align-items:center;flex-wrap:wrap">
        <b style="font-size:14.5px">开票与收款明细</b>
        <span class="small faint">按项目、按合同两个维度查看每一笔开票与到账状态</span>
        <div style="flex:1"></div>
        <n-select v-model:value="fProject" clearable filterable :options="allProjects.map(r => ({ label: r.code + ' · ' + r.name, value: r.id }))" placeholder="全部项目" style="width:230px" @update:value="loadReceipts" />
        <n-select v-model:value="fContract" clearable filterable :options="allContracts.map(c => ({ label: c.no + ' · ' + c.name, value: c.id }))" placeholder="全部合同" style="width:230px" @update:value="loadReceipts" />
        <n-input v-model:value="fQ" placeholder="搜索项目 / 合同" style="width:180px" clearable @update:value="loadReceipts" />
        <TableTools v-model="recVisibleKeys" :cols="REC_COLUMNS" :rows="recRows" :fetch-all="fetchAllRec" filename="开票与收款明细" storage-key="fees-rec" />
      </div>
      <div class="small mut" style="margin-top:8px">当前筛选：{{ recCount }} 笔 · 开票合计 <b class="num">{{ fmt(recTotal) }}</b> 元 · 其中已收 <b class="num">{{ fmt(recReceived) }}</b> 元</div>
    </div>
    <div class="card" style="padding:6px 10px">
      <n-data-table :columns="recColumns" :data="pagedRecRows" :bordered="false" :scroll-x="1020" :pagination="false" />
      <Pager v-model:page="pagerRec.page.value" v-model:page-size="pagerRec.pageSize.value" :total="recCount" />
      <div v-if="!recRows.length" class="faint" style="text-align:center;padding:26px">暂无符合条件的开票</div>
    </div>

    <n-modal v-model:show="showAdd" preset="card" title="新增开票" style="width:480px;border-radius:16px">
      <n-form label-placement="top">
        <n-form-item label="项目">
          <n-select v-model:value="rf.projectId" filterable :options="rows.map(r => ({ label: r.code + ' · ' + r.name, value: r.id }))" placeholder="选择项目" @update:value="onRfProject" />
        </n-form-item>
        <n-form-item label="所属合同（可选）">
          <n-select v-model:value="rf.contractId" clearable :options="rfContracts.map(c => ({ label: c.no + ' · ' + c.name, value: c.id }))" :placeholder="rf.projectId ? '未指定合同' : '先选择项目'" />
        </n-form-item>
        <n-form-item label="开票日期"><n-date-picker fast-year-select fast-month-select v-model:formatted-value="rf.date" value-format="yyyy-MM-dd" type="date" style="width:100%" /></n-form-item>
        <n-form-item label="发票号"><n-input v-model:value="rf.invoiceNo" placeholder="发票号码（可后补）" /></n-form-item>
        <n-form-item label="金额（元）"><n-input-number v-model:value="rf.amount" :min="0" style="width:100%"  :precision="2"/></n-form-item>
        <n-grid :cols="2" :x-gap="12">
          <n-form-item-gi label="方式"><n-select v-model:value="rf.method" :options="['银行转账', '现金', '承兑汇票', '其他'].map(t => ({ label: t, value: t }))" /></n-form-item-gi>
          <n-form-item-gi label="经办人"><n-input v-model:value="rf.handler" /></n-form-item-gi>
        </n-grid>
        <n-form-item label="备注"><n-input v-model:value="rf.note" /></n-form-item>
      </n-form>
      <template #footer>
        <div style="display:flex;justify-content:flex-end;gap:10px">
          <n-button @click="showAdd = false">取消</n-button>
          <n-button type="primary" @click="addReceipt">保存开票</n-button>
        </div>
      </template>
    </n-modal>

    <ReceiptEditModal v-model:show="showRecEdit" :receipt="editRow"
      :project-label="editRow ? editRow.projectCode + ' · ' + editRow.projectName : ''" @saved="load" />
    <PreviewModal ref="previewRef" />
  </div>
</template>
