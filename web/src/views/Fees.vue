<script setup>
import { ref, computed, onMounted, watch, h } from 'vue'
import { useRouter } from 'vue-router'
import { NTag, useMessage } from 'naive-ui'
import api, { errMsg, getAll } from '../api'
import { fmt, statusType, todayStr, iconBtn, thUnit, nameCell } from '../utils'
import TableTools from '../components/TableTools.vue'
import ReceiptFormModal from '../components/ReceiptFormModal.vue'
import PreviewModal from '../components/PreviewModal.vue'
import UploadBtn from '../components/UploadBtn.vue'
import Pager from '../components/Pager.vue'
import { usePager } from '../composables/usePager'

const pagerMain = usePager()
const pagedRows = computed(() => rows.value)

const router = useRouter()
const message = useMessage()
const rows = ref([])
const totals = ref({ feeTotal: 0, receivedTotal: 0, invoicedTotal: 0, projectCount: 0 })
const totalMain = ref(0)
const invoicedTotal = computed(() => totals.value.invoicedTotal || 0)
const allContracts = ref([])
const dimension = ref('invoice')  // invoice 按发票（默认）/ contract 按合同 / project 按项目
const invoiceRows = ref([])
const pagerInv = usePager()
const totalInv = ref(0)
async function loadInvoices(resetPage = true) {
  if (resetPage !== false) pagerInv.reset()
  const { data } = await api.get('/fees/receipts', { params: { page: pagerInv.page.value, pageSize: pagerInv.pageSize.value } })
  invoiceRows.value = data.rows
  totalInv.value = data.count
}
const showForm = ref(false)
const editRow = ref(null)
function openAdd() { editRow.value = null; showForm.value = true }
function openEdit(r) { editRow.value = r; showForm.value = true }
const previewRef = ref(null)
async function confirmReceipt(r) {
  try {
    await api.post(`/projects/${r.projectId}/receipts/${r.id}/confirm`, { receivedDate: todayStr() })
    message.success('已确认收款（到账日期为今天，如需改日期请编辑这张票）')
    load()
  } catch (e) { message.error(errMsg(e)) }
}
async function uploadInvoiceFor(r, file, onProgress) {
  const fd = new FormData()
  fd.append('file', file)
  const { data } = await api.post(`/projects/${r.projectId}/receipts/${r.id}/invoice`, fd,
    { onUploadProgress: (e) => { if (e.total) onProgress(Math.round(e.loaded / e.total * 100)) } })
  return data
}
const expandedInvKeys = ref([])
const INVOICE_COLUMNS = [
  { type: 'expand', width: 36, renderExpand: (r) => h('div', { style: 'padding:4px 8px 8px 36px' }, [
      (r.allocations && r.allocations.length)
        ? h('table', { style: 'width:100%;border-collapse:collapse;font-size:13px' }, [
            h('thead', [h('tr', ['关联项目', '分摊金额（元）'].map((t, i) =>
              h('th', { style: 'text-align:' + (i ? 'right' : 'left') + ';color:var(--sub);padding:6px 8px;border-bottom:1px solid var(--line)' }, t)))]),
            h('tbody', r.allocations.map(a => h('tr', { style: 'cursor:pointer', onClick: () => router.push('/projects/' + a.projectId) }, [
              h('td', { style: 'padding:7px 8px;border-bottom:1px solid var(--line-soft)' }, [h('span', { class: 'num faint', style: 'margin-right:6px' }, a.projectCode), a.projectName]),
              h('td', { class: 'num', style: 'text-align:right;padding:7px 8px;border-bottom:1px solid var(--line-soft)' }, a.amount == null ? '未填' : fmt(a.amount))
            ])))
          ])
        : h('span', { class: 'small faint' }, '未关联项目（整票只挂合同）')
    ]) },
  { title: '开票日期', key: 'date', width: 104 },
  { title: '发票号', key: 'invoiceNo', width: 190, render: (r) => h('div', [
      r.invoiceNo ? h('span', { class: 'num small' }, r.invoiceNo) : h('span', { class: 'faint' }, '未填'),
      h('div', { class: 'psub' }, r.invoiceFileName ? '发票文件已上传' : '未上传发票')]) },
  { title: '开票单位', key: 'issuer', width: 180, ellipsis: { tooltip: true }, render: (r) => r.issuer || h('span', { class: 'faint' }, '—') },
  { title: '所属合同', key: 'contractNo', width: 230, ellipsis: { tooltip: true },
    render: (r) => r.contractNo
      ? h('span', { title: (r.contractName || '') + ((r.allocations && r.allocations.length)
            ? '\n分摊：' + r.allocations.map(a => a.projectName + ' ' + (a.amount == null ? '未填' : fmt(a.amount))).join('；')
            : '\n未关联项目') }, r.contractNo + ' ' + (r.contractName || ''))
      : h('span', { class: 'faint' }, '未指定') },
  { title: '关联项目', key: 'allocations', width: 110, render: (r) => (r.allocations && r.allocations.length)
      ? h('span', { class: 'small' }, r.allocations.length + ' 个项目' + (r.allocations.some(a => a.amount == null) ? ' · 未分摊' : ''))
      : h('span', { class: 'faint small' }, '未关联') },
  { title: thUnit('金额'), titleText: '金额（元）', key: 'amount', width: 145, align: 'right', render: (r) => h('span', { class: 'num', style: 'font-weight:650' }, fmt(r.amount)) },
  { title: '状态', key: 'isReceived', width: 150, render: (r) => r.isReceived
      ? h(NTag, { size: 'small', type: 'success', bordered: false }, () => '已收款 · ' + (r.receivedDate || ''))
      : h(NTag, { size: 'small', type: 'warning', bordered: false }, () => '已开票 · 待收款') },
  { title: '', key: 'act', width: 120, render: (r) => h('div', { style: 'display:flex;align-items:center' }, [
      iconBtn('pencil', 'blue', '编辑', () => openEdit(r)),
      r.invoiceFileName
        ? iconBtn('eye', 'blue', '预览发票：' + r.invoiceFileName, () => previewRef.value?.open(`/projects/${r.projectId}/receipts/${r.id}/invoice/download`, r.invoiceFileName))
        : h(UploadBtn, { size: 'tiny', ghost: true, silent: true, label: '上传发票', upload: (file, prog) => uploadInvoiceFor(r, file, prog), onDone: () => load() }),
      r.isReceived ? null : iconBtn('check', 'green', '确认收款（今天到账）', () => confirmReceipt(r))
    ]) }
]
const contractRows = ref([])
const expandedKeys = ref([])
async function loadByContract() {
  const { data } = await api.get('/fees/by-contract')
  contractRows.value = data.rows
}

async function load(resetPage = true) {
  if (resetPage !== false) pagerMain.reset()
  const { data } = await api.get('/fees', { params: { page: pagerMain.page.value, pageSize: pagerMain.pageSize.value } })
  rows.value = data.rows
  totals.value = data.totals
  totalMain.value = data.total
  loadByContract()
  loadInvoices()
}
const allProjects = ref([])
onMounted(async () => {
  allContracts.value = await getAll('/contracts')
  allProjects.value = await getAll('/projects')
  load()
})
watch([pagerMain.page, pagerMain.pageSize], () => load(false))
watch([pagerInv.page, pagerInv.pageSize], () => loadInvoices(false))

const ALL_COLUMNS = [
  { title: '编号', key: 'code', width: 118, render: (r) => h('span', { class: 'num faint' }, r.code) },
  { title: '项目名称', key: 'name', render: (r) => h('div', [h('div', { class: 'pname' }, [nameCell(r.name)]), h('div', { class: 'psub' }, r.client)]) },
  { title: '所属合同', key: 'contractNo', width: 150, ellipsis: { tooltip: true }, render: (r) => r.contractNo ? h('span', { title: r.contractName || '' }, r.contractNo) : h('span', { class: 'faint' }, '未关联') },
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
const CONTRACT_COLUMNS = [
  { type: 'expand', width: 36, renderExpand: (r) => h('div', { style: 'padding:4px 8px 8px 36px' }, [
      h('table', { style: 'width:100%;border-collapse:collapse;font-size:13px' }, [
        h('thead', [h('tr', ['分摊项目', '应收（元）', '已开票（元）', '已收（元）', '待收（元）'].map((t, i) =>
          h('th', { style: 'text-align:' + (i ? 'right' : 'left') + ';color:var(--sub);padding:6px 8px;border-bottom:1px solid var(--line)' }, t)))]),
        h('tbody', [...r.projects.map(p => h('tr', { style: 'cursor:pointer', onClick: () => router.push('/projects/' + p.id) }, [
          h('td', { style: 'padding:7px 8px;border-bottom:1px solid var(--line-soft)' }, [h('span', { class: 'num faint', style: 'margin-right:6px' }, p.code), p.name]),
          ...[p.fee, p.invoiced, p.received, Math.max(p.fee - p.received, 0)].map((v, i) =>
            h('td', { class: 'num' + (i === 3 && v > 0 ? ' neg' : ''), style: 'text-align:right;padding:7px 8px;border-bottom:1px solid var(--line-soft)' }, fmt(v)))
        ])),
        ...(r.unallocatedInvoiced > 0 ? [h('tr', [
          h('td', { style: 'padding:7px 8px' }, [h('span', { class: 'faint' }, '未分摊（整票只挂合同）')]),
          h('td', { class: 'sub' }, ''), h('td', { class: 'num', style: 'text-align:right;padding:7px 8px' }, '—'),
          h('td', { class: 'num', style: 'text-align:right;padding:7px 8px' }, '—'),
          h('td', { class: 'num', style: 'text-align:right;padding:7px 8px' }, fmt(r.unallocatedInvoiced)),
          h('td', { class: 'num', style: 'text-align:right;padding:7px 8px' }, fmt(r.unallocatedReceived || 0)),
          h('td', { class: 'num', style: 'text-align:right;padding:7px 8px' }, fmt(Math.max(r.unallocatedInvoiced - (r.unallocatedReceived || 0), 0)))
        ])] : [])])
      ])
    ]) },
  { title: '合同', key: 'name', render: (r) => h('div', [
      h('div', { class: 'pname' }, [nameCell(r.name),
        r.amount == null && r.no ? h(NTag, { size: 'small', type: 'success', bordered: false, style: 'margin-left:6px' }, () => '框架') : null,
        r.amount != null && r.fee > r.amount ? h('span', { class: 'small', style: 'color:#c0392b;margin-left:6px' }, '分摊合计超过合同金额') : null]),
      h('div', { class: 'psub' }, (r.no || '项目未关联合同') + ' · ' + r.projectCount + ' 个项目')
    ]) },
  { title: '甲方', key: 'partyA', width: 190, ellipsis: { tooltip: true }, render: (r) => r.partyA || '—' },
  { title: thUnit('合同金额'), titleText: '合同金额（元）', key: 'amount', width: 150, align: 'right', render: (r) => r.amount == null ? h('span', { class: 'faint' }, '按实结算') : h('span', { class: 'num' }, fmt(r.amount)) },
  { title: thUnit('应收'), titleText: '应收（元）', key: 'fee', width: 145, align: 'right', render: (r) => h('span', { class: 'num', style: 'font-weight:650' }, fmt(r.fee)) },
  { title: thUnit('已开票'), titleText: '已开票（元）', key: 'invoiced', width: 145, align: 'right', render: (r) => h('span', { class: 'num' }, fmt(r.invoiced)) },
  { title: thUnit('已收'), titleText: '已收（元）', key: 'received', width: 145, align: 'right', render: (r) => h('span', { class: 'num' }, fmt(r.received)) },
  { title: thUnit('待收'), titleText: '待收（元）', key: 'left', width: 145, align: 'right', render: (r) => h('span', { class: 'num' + (r.fee - r.received > 0 ? ' neg' : '') }, fmt(Math.max(r.fee - r.received, 0))) }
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
        <b style="font-size:14.5px">收费明细</b>
        <n-radio-group v-model:value="dimension" size="small">
          <n-radio-button value="invoice">按发票</n-radio-button>
          <n-radio-button value="contract">按合同</n-radio-button>
          <n-radio-button value="project">按项目</n-radio-button>
        </n-radio-group>
        <span class="small faint">{{ dimension === 'invoice' ? '每行一张票，可编辑、上传发票、确认收款' : dimension === 'contract' ? '整行任意位置点击展开/收起项目分摊' : '按项目展示' }}</span>
        <div style="flex:1"></div>
        <TableTools v-if="dimension === 'project'" v-model="visibleKeys" :cols="ALL_COLUMNS" :rows="rows" :fetch-all="fetchAllMain" filename="项目收费明细" storage-key="fees-main" />
        <n-button type="primary" @click="openAdd">+ 新增开票</n-button>
      </div>
    </div>
    <div class="card" style="padding:6px 10px">
      <template v-if="dimension === 'invoice'">
        <n-data-table :columns="INVOICE_COLUMNS" :data="invoiceRows" :bordered="false" :scroll-x="1250" :pagination="false"
          :row-key="(r) => r.id" v-model:expanded-row-keys="expandedInvKeys" />
        <Pager v-model:page="pagerInv.page.value" v-model:page-size="pagerInv.pageSize.value" :total="totalInv" />
      </template>
      <n-data-table v-else-if="dimension === 'contract'" :columns="CONTRACT_COLUMNS" :data="contractRows" :bordered="false" :scroll-x="1180" :pagination="false"
        :row-key="(r) => r.id ?? 'none'" v-model:expanded-row-keys="expandedKeys"
        :row-props="(row) => ({ style: 'cursor:pointer', onClick: () => { const k = row.id ?? 'none'; expandedKeys = expandedKeys.includes(k) ? expandedKeys.filter(x => x !== k) : [...expandedKeys, k] } })" />
      <template v-else>
        <n-data-table :columns="columns" :data="pagedRows" :bordered="false" :scroll-x="1210" :pagination="false"
          :row-props="(row) => ({ style: 'cursor:pointer', onClick: () => router.push('/projects/' + row.id) })" />
        <Pager v-model:page="pagerMain.page.value" v-model:page-size="pagerMain.pageSize.value" :total="totalMain" />
      </template>
      <div v-if="dimension === 'invoice' && !invoiceRows.length" class="faint" style="text-align:center;padding:26px">暂无开票，点右上角「新增开票」登记</div>
      <div v-if="dimension === 'contract' && !contractRows.length" class="faint" style="text-align:center;padding:26px">暂无合同收费数据</div>
      <div v-if="dimension === 'project' && !rows.length" class="faint" style="text-align:center;padding:26px">暂无项目收费数据</div>
      <p class="small faint" style="padding:6px 10px">新增开票须选所属合同，分摊要么都不填、要么都填且合计等于开票金额；按项目时点击行进入项目详情。</p>
    </div>

    <ReceiptFormModal v-model:show="showForm" :receipt="editRow" @saved="load" />
    <PreviewModal ref="previewRef" />
  </div>
</template>
