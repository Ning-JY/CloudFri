<script setup>
import { ref, computed, onMounted, watch, h } from 'vue'
import { useRouter } from 'vue-router'
import { NTag, useMessage } from 'naive-ui'
import api, { errMsg, getAll } from '../api'
import { fmt, statusType, todayStr, iconBtn, thUnit, nameCell } from '../utils'
import TableTools from '../components/TableTools.vue'
import AllocEditor from '../components/AllocEditor.vue'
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
const dimension = ref('contract')  // contract 按合同（默认）/ project 按项目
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
}
const allProjects = ref([])
onMounted(async () => {
  allContracts.value = await getAll('/contracts')
  allProjects.value = await getAll('/projects')
  load()
})
watch([pagerMain.page, pagerMain.pageSize], () => load(false))

// 新增开票（直接在本页登记，不必进项目详情；选项目后可指定该项目关联的合同）
const showAdd = ref(false)
const rf = ref({ projectId: null, contractId: null, date: todayStr(), amount: null, method: '银行转账', handler: '', note: '', invoiceNo: '' })
const rfAllocations = ref([])
const rfContracts = ref([])
function openAdd() {
  rf.value = { projectId: null, contractId: null, date: todayStr(), amount: null, method: '银行转账', handler: '', note: '', invoiceNo: '' }
  rfAllocations.value = []
  rfContracts.value = []
  showAdd.value = true
}
async function onRfProject(pid) {
  rfAllocations.value = pid ? [{ projectId: pid, amount: rf.value.amount }] : []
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
      date: rf.value.date, amount: rf.value.amount, method: rf.value.method, handler: rf.value.handler, note: rf.value.note, contractId: rf.value.contractId, invoiceNo: rf.value.invoiceNo || null,
      allocations: rfAllocations.value.filter(a => a.projectId && a.amount > 0)
    })
    message.success('开票已登记（待收款）')
    showAdd.value = false
    load()
  } catch (e) { message.error(errMsg(e)) }
}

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
        h('tbody', r.projects.map(p => h('tr', { style: 'cursor:pointer', onClick: () => router.push('/projects/' + p.id) }, [
          h('td', { style: 'padding:7px 8px;border-bottom:1px solid var(--line-soft)' }, [h('span', { class: 'num faint', style: 'margin-right:6px' }, p.code), p.name]),
          ...[p.fee, p.invoiced, p.received, Math.max(p.fee - p.received, 0)].map((v, i) =>
            h('td', { class: 'num' + (i === 3 && v > 0 ? ' neg' : ''), style: 'text-align:right;padding:7px 8px;border-bottom:1px solid var(--line-soft)' }, fmt(v)))
        ])))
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
          <n-radio-button value="contract">按合同</n-radio-button>
          <n-radio-button value="project">按项目</n-radio-button>
        </n-radio-group>
        <span class="small faint">{{ dimension === 'contract' ? '点击行首箭头展开各项目分摊' : '按项目展示' }}</span>
        <div style="flex:1"></div>
        <TableTools v-if="dimension === 'project'" v-model="visibleKeys" :cols="ALL_COLUMNS" :rows="rows" :fetch-all="fetchAllMain" filename="项目收费明细" storage-key="fees-main" />
        <n-button type="primary" @click="openAdd">+ 新增开票</n-button>
      </div>
    </div>
    <div class="card" style="padding:6px 10px">
      <n-data-table v-if="dimension === 'contract'" :columns="CONTRACT_COLUMNS" :data="contractRows" :bordered="false" :scroll-x="1180" :pagination="false"
        :row-key="(r) => r.id ?? 'none'" v-model:expanded-row-keys="expandedKeys" />
      <template v-else>
        <n-data-table :columns="columns" :data="pagedRows" :bordered="false" :scroll-x="1210" :pagination="false"
          :row-props="(row) => ({ style: 'cursor:pointer', onClick: () => router.push('/projects/' + row.id) })" />
        <Pager v-model:page="pagerMain.page.value" v-model:page-size="pagerMain.pageSize.value" :total="totalMain" />
      </template>
      <div v-if="dimension === 'contract' && !contractRows.length" class="faint" style="text-align:center;padding:26px">暂无合同收费数据</div>
      <div v-if="dimension === 'project' && !rows.length" class="faint" style="text-align:center;padding:26px">暂无项目收费数据</div>
      <p class="small faint" style="padding:6px 10px">点右上角「新增开票」直接登记，一张票可分摊多个项目；按项目时点击行进入项目详情。</p>
    </div>

    <n-modal v-model:show="showAdd" preset="card" title="新增开票" style="width:560px;border-radius:16px">
      <n-form label-placement="top">
        <n-form-item label="项目">
          <n-select v-model:value="rf.projectId" filterable :options="rows.map(r => ({ label: r.code + ' · ' + r.name, value: r.id }))" placeholder="选择项目" @update:value="onRfProject" />
        </n-form-item>
        <n-form-item label="所属合同（可选）">
          <n-select v-model:value="rf.contractId" clearable :options="rfContracts.map(c => ({ label: c.no + ' · ' + c.name, value: c.id }))" :placeholder="rf.projectId ? '未指定合同' : '先选择项目'" />
        </n-form-item>
        <n-form-item label="开票日期"><n-date-picker fast-year-select fast-month-select v-model:formatted-value="rf.date" value-format="yyyy-MM-dd" type="date" style="width:100%" /></n-form-item>
        <n-form-item label="发票号"><n-input v-model:value="rf.invoiceNo" placeholder="发票号码（可后补）" /></n-form-item>
        <n-form-item label="整票金额（元）"><n-input-number v-model:value="rf.amount" :min="0" style="width:100%"  :precision="2"/></n-form-item>
        <n-form-item label="项目分摊（一张票可分摊多个项目，合计须等于整票金额）">
          <AllocEditor v-model="rfAllocations" :projects="allProjects" :total="rf.amount" />
        </n-form-item>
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

  </div>
</template>
