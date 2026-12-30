<script setup>
import { ref, computed, onMounted, h, nextTick } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { NButton, NTag, useMessage, useDialog } from 'naive-ui'
import api, { errMsg } from '../api'
import { avatarFor, iconBtn } from '../utils'
import { useAuthStore } from '../stores/auth'
import TableTools from '../components/TableTools.vue'
import Pager from '../components/Pager.vue'
import MemberFormModal from '../components/MemberFormModal.vue'
import { usePager } from '../composables/usePager'

const route = useRoute()
const router = useRouter()
const message = useMessage()
const auth = useAuthStore()

const pagerMembers = usePager()
const members = ref([])
const departments = ref([])
// 证件汇总（按成员）：{ [memberId]: { total, expired, expiring } }，名单上的证件角标用
const certSummary = ref({})
const pagedMembers = computed(() => pagerMembers.slice(members.value))

async function loadAll() {
  const m = await api.get('/members?includeInactive=true')
  members.value = m.data
  const dp = await api.get('/departments?includeInactive=true')
  departments.value = dp.data
  await loadCertSummary()
}
async function loadCertSummary() {
  try {
    const { data } = await api.get('/members/cert-summary')
    certSummary.value = Object.fromEntries(data.map(s => [s.memberId, s]))
  } catch { certSummary.value = {} }
}
onMounted(async () => {
  await loadAll()
  // 部门管理里点成员跳转过来：?hl=成员Id → 翻到所在页并高亮该行
  const hl = Number(route.query.hl)
  if (hl) {
    const idx = members.value.findIndex(x => x.id === hl)
    if (idx >= 0) {
      pagerMembers.page.value = Math.floor(idx / pagerMembers.pageSize.value) + 1
      flashRow(hl)
    }
  }
})

// ---------- 成员编辑（弹窗组件与人员详情共用） ----------
const showMember = ref(false)
const memberTarget = ref(null)
function openMember(m) { memberTarget.value = m; showMember.value = true }
async function toggleMember(m) {
  const { data } = await api.post(`/members/${m.id}/toggle-active`)
  message.success(data.isActive ? '已启用' : '已停用'); loadAll()
}
const highlightId = ref(null)
function memberRowProps(row) {
  return { 'data-mid': row.id, class: row.id === highlightId.value ? 'row-flash' : '' }
}
function flashRow(id) {
  highlightId.value = id
  nextTick(() => {
    setTimeout(() => {
      document.querySelector(`[data-mid="${id}"]`)?.scrollIntoView({ behavior: 'smooth', block: 'center' })
    }, 80)
    setTimeout(() => { if (highlightId.value === id) highlightId.value = null }, 2800)
  })
}

const MEMBER_COLUMNS = [
  { title: '头像', key: 'avatar', width: 70, exportValue: () => '', render: (r) => h('img', { src: avatarFor(r), style: 'width:36px;height:36px;border-radius:50%;object-fit:cover' }) },
  { title: '姓名', key: 'name', render: (r) => h('a', { class: 'member-link', title: '查看人员详情', onClick: () => router.push('/members/' + r.id) }, r.name) },
  { title: '职务', key: 'title', width: 110, render: (r) => r.title || '—' },
  { title: '性别', key: 'gender', width: 70, exportValue: (r) => r.gender === 'F' ? '女' : '男', render: (r) => r.gender === 'F' ? '女' : '男' },
  { title: '电话', key: 'phone', render: (r) => r.phone || '—' },
  { title: '部门', key: 'department', width: 210, exportValue: (r) => (r.departments || []).map(d => d.isPrimary ? d.name + '（主）' : d.name).join('、'),
    render: (r) => (r.departments && r.departments.length)
      ? h('span', { style: 'display:inline-flex;flex-wrap:wrap;gap:4px' }, r.departments.map(d => h(NTag, { size: 'small', bordered: false, type: d.isPrimary ? 'success' : 'default' }, () => d.isPrimary ? d.name + ' · 主' : d.name)))
      : '—' },
  { title: '证件', key: 'certs', width: 196, exportValue: (r) => { const s = certSummary.value[r.id]; return s ? `${s.total} 份` : '0 份' },
    render: (r) => { const s = certSummary.value[r.id] || { total: 0, expired: 0, expiring: 0 }
      return h('span', { style: 'display:inline-flex;align-items:center;gap:4px;flex-wrap:wrap' }, [
        h(NButton, { size: 'tiny', title: '在人员详情中维护证件', onClick: () => router.push('/members/' + r.id + '#certs') }, () => `证件 ${s.total}`),
        s.expired ? h(NTag, { size: 'tiny', type: 'error', bordered: false }, () => `已过期 ${s.expired}`) : null,
        s.expiring ? h(NTag, { size: 'tiny', type: 'warning', bordered: false }, () => `临期 ${s.expiring}`) : null
      ]) } },
  { title: '备注', key: 'remark', ellipsis: { tooltip: true }, render: (r) => r.remark || '—' },
  { title: '状态', key: 'isActive', width: 90, exportValue: (r) => r.isActive ? '在职' : '已停用', render: (r) => h(NTag, { size: 'small', type: r.isActive ? 'success' : 'default', bordered: false }, () => r.isActive ? '在职' : '已停用') },
  ...(auth.hasPerm('member:manage') ? [{ title: '操作', key: 'act', width: 110, exportValue: () => '', render: (r) => h('div', { style: 'display:flex' }, [
    iconBtn('pencil', 'green', '编辑', () => openMember(r)),
    iconBtn('power', r.isActive ? 'orange' : 'green', r.isActive ? '停用' : '启用', () => toggleMember(r))
  ]) }] : [])
]
const memberVisibleKeys = ref(MEMBER_COLUMNS.map(c => c.key))
const memberColumns = computed(() => MEMBER_COLUMNS.filter(c => memberVisibleKeys.value.includes(c.key)))
</script>

<template>
  <div>
    <div class="card">
      <div class="card-h"><h3>成员名单</h3><div class="sp"></div><span class="small faint">项目负责人与团队分工选择；点姓名进人员详情，证件档案在详情页维护</span>
        <TableTools v-model="memberVisibleKeys" :cols="MEMBER_COLUMNS" :rows="members" filename="成员名单" storage-key="members" />
        <n-button v-if="auth.hasPerm('member:manage')" type="primary" size="small" @click="openMember(null)">+ 新增成员</n-button></div>
      <n-data-table table-layout="fixed" :columns="memberColumns" :data="pagedMembers" :bordered="false" :pagination="false" :row-props="memberRowProps" />
      <Pager v-model:page="pagerMembers.page.value" v-model:page-size="pagerMembers.pageSize.value" :total="members.length" />
    </div>

    <MemberFormModal v-model:show="showMember" :member="memberTarget" :departments="departments"
      :next-sort="members.length + 1" @saved="loadAll" />
  </div>
</template>

<style scoped>
:deep(.row-flash td) { animation: rowFlash 2.8s ease-out; }
:deep(.member-link) { font-weight: 700; color: var(--pri-d); cursor: pointer; }
:deep(.member-link:hover) { text-decoration: underline; }
@keyframes rowFlash { 0%, 55% { background: rgba(64, 152, 104, .18); } 100% { background: transparent; } }
</style>
