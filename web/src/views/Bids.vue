<script setup>
import { ref, computed, onMounted, watch, h } from 'vue'
import { useRouter } from 'vue-router'
import { NTag, useMessage } from 'naive-ui'
import { useAuthStore } from '../stores/auth'
import api, { errMsg } from '../api'
import { fmt } from '../utils'
import Pager from '../components/Pager.vue'
import { usePager } from '../composables/usePager'

const router = useRouter()
const message = useMessage()
const auth = useAuthStore()
const rows = ref([])
const summary = ref({ total: 0, won: 0, winRate: null, winAmount: 0 })
const q = ref('')
const status = ref('')
const year = ref(null)
const STATUSES = ['报名中', '编制中', '已递交', '已开标', '已中标', '未中标', '流标废标']
const pager = usePager()
watch([pager.page, pager.pageSize], () => load(false))
const total = ref(0)
const members = ref([])

function filterParams() {
  const p = {}
  if (q.value) p.q = q.value
  if (status.value) p.status = status.value
  if (year.value) p.year = year.value
  return p
}
async function load(resetPage = true) {
  if (resetPage !== false) pager.reset()
  const { data } = await api.get('/bids', { params: { ...filterParams(), page: pager.page.value, pageSize: pager.pageSize.value } })
  rows.value = data.rows
  total.value = data.total
  summary.value = data.summary
}
onMounted(async () => {
  load()
  const { data } = await api.get('/members')
  members.value = (Array.isArray(data) ? data : data.rows || []).filter(m => m.isActive !== false)
})

function statusTag(s) {
  const type = s === '已中标' ? 'success' : s === '未中标' || s === '流标废标' ? 'error'
    : s === '已递交' || s === '已开标' ? 'info' : 'warning'
  return h(NTag, { size: 'small', type, bordered: false }, () => s)
}
function deadlineCell(r) {
  if (!r.deadline) return h('span', { class: 'faint' }, '—')
  const d = new Date(r.deadline)
  const days = (d - Date.now()) / 86400000
  const active = ['报名中', '编制中'].includes(r.status)
  const urgent = active && days >= 0 && days <= 3
  const overdue = active && days < 0
  return h('span', { style: urgent || overdue ? 'color:var(--danger,#d03050);font-weight:650' : '' },
    r.deadline.replace('T', ' ').slice(0, 16) + (overdue ? '（已过）' : urgent ? '（临近）' : ''))
}
const COLUMNS = [
  { title: '项目名称', key: 'name', minWidth: 220, render: (r) => h('div', [
      h('div', { style: 'font-weight:600' }, r.name),
      h('div', { class: 'psub' }, r.client + (r.agency ? ' · 代理：' + r.agency : ''))
    ]) },
  { title: '投标截止', key: 'deadline', width: 170, render: deadlineCell },
  { title: '开标时间', key: 'openDate', width: 150, render: (r) => r.openDate ? r.openDate.replace('T', ' ').slice(0, 16) : h('span', { class: 'faint' }, '—') },
  { title: '招标限价（元）', key: 'limitAmount', width: 140, align: 'right', render: (r) => h('span', { class: 'num' }, fmt(r.limitAmount)) },
  { title: '保证金（元）', key: 'deposit', width: 120, align: 'right', render: (r) => h('span', { class: 'num' }, fmt(r.deposit)) },
  { title: '中标金额（元）', key: 'winAmount', width: 140, align: 'right', render: (r) => h('span', { class: 'num' }, fmt(r.winAmount)) },
  { title: '负责人', key: 'ownerName', width: 90, render: (r) => r.ownerName || h('span', { class: 'faint' }, '—') },
  { title: '文件', key: 'fileCount', width: 70, align: 'center', render: (r) => r.fileCount + ' 个' },
  { title: '状态', key: 'status', width: 110, render: (r) => h('div', { style: 'display:flex;gap:6px;align-items:center' }, [
      statusTag(r.status),
      r.projectId ? h(NTag, { size: 'small', type: 'success', bordered: false }, () => '已生成项目') : null
    ]) }
]

// 新建
const showForm = ref(false)
const bf = ref({})
function openCreate() {
  bf.value = { name: '', client: '', agency: '', deadline: null, openDate: null, limitAmount: null, deposit: null, winAmount: null, status: '报名中', ownerMemberId: null, note: '' }
  showForm.value = true
}
async function save() {
  if (!bf.value.name) { message.warning('请填写项目名称'); return }
  if (!bf.value.client) { message.warning('请填写招标人'); return }
  try {
    await api.post('/bids', { ...bf.value, agency: bf.value.agency || null, note: bf.value.note || null })
    message.success('已保存')
    showForm.value = false
    load()
  } catch (e) { message.error(errMsg(e)) }
}
</script>

<template>
  <div>
    <div class="kpi-grid">
      <div class="kpi blue"><div class="lb">投标总数</div><div class="vl">{{ summary.total }} <small>个</small></div></div>
      <div class="kpi green"><div class="lb">已中标</div><div class="vl">{{ summary.won }} <small>个</small></div></div>
      <div class="kpi orange"><div class="lb">中标率</div><div class="vl">{{ summary.winRate == null ? '—' : summary.winRate + '%' }}</div><small class="sub">按已中标 /（已中标+未中标）</small></div>
      <div class="kpi purple"><div class="lb">中标金额合计</div><div class="vl">{{ fmt(summary.winAmount) }} <small>元</small></div></div>
    </div>

    <div class="card" style="padding:14px 18px">
      <div style="display:flex;gap:10px;flex-wrap:wrap;align-items:center">
        <n-input v-model:value="q" placeholder="搜项目名称 / 招标人 / 代理" clearable style="width:240px" @keyup.enter="load()" @clear="load()" />
        <n-select v-model:value="status" :options="STATUSES.map(s => ({ label: s, value: s }))" placeholder="全部状态" clearable style="width:140px" @update:value="load()" />
        <n-input-number v-model:value="year" placeholder="年份" :show-button="false" clearable style="width:110px" @keyup.enter="load()" />
        <n-button @click="load()">查询</n-button>
        <span style="flex:1"></span>
        <n-button v-if="auth.hasPerm('bid:create')" type="primary" @click="openCreate">+ 新增投标</n-button>
      </div>
    </div>

    <div class="card" style="padding:6px 10px">
      <n-data-table :columns="COLUMNS" :data="rows" :bordered="false" :scroll-x="1250" :pagination="false"
        :row-props="(r) => ({ style: 'cursor:pointer', onClick: () => router.push('/bids/' + r.id) })" />
      <Pager v-model:page="pager.page.value" v-model:page-size="pager.pageSize.value" :total="total" />
    </div>

    <n-modal :mask-closable="false" v-model:show="showForm" preset="card" title="新增投标" style="width:640px;max-width:94vw">
      <n-form label-placement="left" label-width="96">
        <n-form-item label="项目名称"><n-input v-model:value="bf.name" placeholder="投标项目名称" /></n-form-item>
        <n-form-item label="招标人"><n-input v-model:value="bf.client" placeholder="甲方 / 招标人" /></n-form-item>
        <n-form-item label="招标代理"><n-input v-model:value="bf.agency" placeholder="选填" /></n-form-item>
        <div style="display:grid;grid-template-columns:1fr 1fr;gap:12px">
          <n-form-item label="投标截止"><n-date-picker v-model:formatted-value="bf.deadline" type="datetime" value-format="yyyy-MM-dd HH:mm:ss" clearable style="width:100%" /></n-form-item>
          <n-form-item label="开标时间"><n-date-picker v-model:formatted-value="bf.openDate" type="datetime" value-format="yyyy-MM-dd HH:mm:ss" clearable style="width:100%" /></n-form-item>
          <n-form-item label="招标限价"><n-input-number v-model:value="bf.limitAmount" :precision="2" :show-button="false" placeholder="元" style="width:100%" /></n-form-item>
          <n-form-item label="投标保证金"><n-input-number v-model:value="bf.deposit" :precision="2" :show-button="false" placeholder="元" style="width:100%" /></n-form-item>
          <n-form-item label="状态"><n-select v-model:value="bf.status" :options="STATUSES.map(s => ({ label: s, value: s }))" /></n-form-item>
          <n-form-item label="负责人"><n-select v-model:value="bf.ownerMemberId" :options="members.map(m => ({ label: m.name, value: m.id }))" clearable placeholder="选填" /></n-form-item>
        </div>
        <n-form-item label="备注"><n-input v-model:value="bf.note" type="textarea" :rows="2" placeholder="选填" /></n-form-item>
      </n-form>
      <template #footer>
        <div style="display:flex;justify-content:flex-end;gap:10px">
          <n-button @click="showForm = false">取消</n-button>
          <n-button type="primary" @click="save">保存</n-button>
        </div>
      </template>
    </n-modal>
  </div>
</template>
