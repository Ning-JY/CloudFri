<script setup>
import { ref, computed, onMounted, h, nextTick } from 'vue'
import { useRoute } from 'vue-router'
import { NButton, NTag, useMessage, useDialog } from 'naive-ui'
import api, { errMsg } from '../api'
import { avatarFor, iconBtn, fmtSize, AVATAR_PRESETS } from '../utils'
import { useAuthStore } from '../stores/auth'
import { useDicts } from '../stores/dicts'
import TableTools from '../components/TableTools.vue'
import Pager from '../components/Pager.vue'
import UploadBtn from '../components/UploadBtn.vue'
import PreviewModal from '../components/PreviewModal.vue'
import { usePager } from '../composables/usePager'

const route = useRoute()
const message = useMessage()
const dialog = useDialog()
const auth = useAuthStore()
const dictStore = useDicts()
const previewRef = ref(null)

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

// ---------- 成员（自基础设置迁出，逻辑保持一致） ----------
const showMember = ref(false)
const mf = ref({})
const avatarTab = ref('M')
const deptOptions = computed(() => departments.value
  .filter(d => d.isActive || (mf.value.departmentIds || []).includes(d.id))
  .map(d => ({ label: (d.parentName ? d.parentName + ' / ' : '') + d.name + (d.isActive ? '' : '（已停用）'), value: d.id })))
const primaryOptions = computed(() => (mf.value.departmentIds || [])
  .map(id => departments.value.find(d => d.id === id)).filter(Boolean)
  .map(d => ({ label: d.name, value: d.id })))
function onDeptIdsChange(ids) {
  if (!ids || !ids.includes(mf.value.primaryDepartmentId)) mf.value.primaryDepartmentId = ids && ids.length ? ids[0] : null
}
function openMember(m) {
  mf.value = m
    ? { ...m, departmentIds: (m.departments || []).map(d => d.id), primaryDepartmentId: (m.departments || []).find(d => d.isPrimary)?.id ?? null }
    : { name: '', gender: 'M', phone: '', remark: '', avatarPath: null, sort: members.value.length + 1, departmentIds: [], primaryDepartmentId: null }
  avatarTab.value = mf.value.gender === 'F' ? 'F' : 'M'
  showMember.value = true
}
async function saveMember() {
  try {
    if (mf.value.id) await api.put('/members/' + mf.value.id, mf.value)
    else await api.post('/members', mf.value)
    message.success('已保存'); showMember.value = false; loadAll()
  } catch (e) { message.error(errMsg(e)) }
}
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

// ---------- 证件档案 ----------
const showCerts = ref(false)
const certMember = ref(null)
const certs = ref([])
async function loadCerts() {
  if (!certMember.value) return
  const { data } = await api.get(`/members/${certMember.value.id}/certs`)
  certs.value = data
}
async function openCerts(m) {
  certMember.value = m
  showCerts.value = true
  await loadCerts()
}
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
    if (cf.value.id) await api.put(`/members/${certMember.value.id}/certs/${cf.value.id}`, body)
    else await api.post(`/members/${certMember.value.id}/certs`, body)
    message.success('已保存'); showCertForm.value = false
    await loadCerts(); loadCertSummary()
  } catch (e) { message.error(errMsg(e)) }
}
function delCert(c) {
  dialog.warning({
    title: '删除证件', content: `删除「${c.name}」？扫描件文件也会一并删除。`, positiveText: '删除', negativeText: '取消',
    onPositiveClick: async () => {
      try {
        await api.delete(`/members/${certMember.value.id}/certs/${c.id}`)
        message.success('已删除'); await loadCerts(); loadCertSummary()
      } catch (e) { message.error(errMsg(e)) }
    }
  })
}
async function uploadCertFile(cert, file, onProgress) {
  const fd = new FormData()
  fd.append('file', file)
  const { data } = await api.post(`/members/${certMember.value.id}/certs/${cert.id}/file`, fd,
    { onUploadProgress: (e) => { if (e.total) onProgress(Math.round(e.loaded / e.total * 100)) } })
  return data
}
async function downloadCert(cert) {
  try {
    const { data } = await api.get(`/members/${certMember.value.id}/certs/${cert.id}/file/download`, { responseType: 'blob' })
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
      r.fileName ? iconBtn('eye', 'blue', '预览', () => previewRef.value?.open(`/members/${certMember.value.id}/certs/${r.id}/file/download`, r.fileName)) : null,
      r.fileName ? iconBtn('download', 'green', '下载', () => downloadCert(r)) : null,
      auth.hasPerm('member:manage') ? h(UploadBtn, { size: 'tiny', ghost: true, silent: true, label: r.fileName ? '重传' : '上传', upload: (f, p) => uploadCertFile(r, f, p), onDone: () => loadCerts() }) : null,
      auth.hasPerm('member:manage') ? iconBtn('pencil', 'green', '编辑', () => openCert(r)) : null,
      auth.hasPerm('member:manage') ? iconBtn('trash', 'red', '删除', () => delCert(r)) : null
    ]) }
]

const MEMBER_COLUMNS = [
  { title: '头像', key: 'avatar', width: 70, exportValue: () => '', render: (r) => h('img', { src: avatarFor(r), style: 'width:36px;height:36px;border-radius:50%;object-fit:cover' }) },
  { title: '姓名', key: 'name', render: (r) => h('b', r.name) },
  { title: '性别', key: 'gender', width: 70, exportValue: (r) => r.gender === 'F' ? '女' : '男', render: (r) => r.gender === 'F' ? '女' : '男' },
  { title: '电话', key: 'phone', render: (r) => r.phone || '—' },
  { title: '部门', key: 'department', width: 210, exportValue: (r) => (r.departments || []).map(d => d.isPrimary ? d.name + '（主）' : d.name).join('、'),
    render: (r) => (r.departments && r.departments.length)
      ? h('span', { style: 'display:inline-flex;flex-wrap:wrap;gap:4px' }, r.departments.map(d => h(NTag, { size: 'small', bordered: false, type: d.isPrimary ? 'success' : 'default' }, () => d.isPrimary ? d.name + ' · 主' : d.name)))
      : '—' },
  { title: '证件', key: 'certs', width: 196, exportValue: (r) => { const s = certSummary.value[r.id]; return s ? `${s.total} 份` : '0 份' },
    render: (r) => { const s = certSummary.value[r.id] || { total: 0, expired: 0, expiring: 0 }
      return h('span', { style: 'display:inline-flex;align-items:center;gap:4px;flex-wrap:wrap' }, [
        h(NButton, { size: 'tiny', onClick: () => openCerts(r) }, () => `证件 ${s.total}`),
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
      <div class="card-h"><h3>成员名单</h3><div class="sp"></div><span class="small faint">项目负责人与团队分工选择；点「证件」维护该成员的证件档案</span>
        <TableTools v-model="memberVisibleKeys" :cols="MEMBER_COLUMNS" :rows="members" filename="成员名单" storage-key="members" />
        <n-button v-if="auth.hasPerm('member:manage')" type="primary" size="small" @click="openMember(null)">+ 新增成员</n-button></div>
      <n-data-table table-layout="fixed" :columns="memberColumns" :data="pagedMembers" :bordered="false" :pagination="false" :row-props="memberRowProps" />
      <Pager v-model:page="pagerMembers.page.value" v-model:page-size="pagerMembers.pageSize.value" :total="members.length" />
    </div>

    <n-modal :mask-closable="false" v-model:show="showMember" preset="card" :title="mf.id ? '编辑成员' : '新增成员'" style="width:560px;border-radius:16px">
      <n-form label-placement="top">
        <n-form-item label="姓名"><n-input v-model:value="mf.name" /></n-form-item>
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
        <n-button @click="showMember = false">取消</n-button><n-button type="primary" @click="saveMember">保存</n-button>
      </div></template>
    </n-modal>

    <n-drawer :mask-closable="false" v-model:show="showCerts" :width="960" placement="right">
      <n-drawer-content :title="(certMember?.name || '') + ' · 证件档案'" closable>
        <div style="display:flex;align-items:center;margin-bottom:12px">
          <span class="small faint">有效期 90 天内标黄、已过期标红；无有效期视为长期</span>
          <div style="flex:1"></div>
          <n-button v-if="auth.hasPerm('member:manage')" type="primary" size="small" @click="openCert(null)">+ 新增证件</n-button>
        </div>
        <n-data-table table-layout="fixed" :columns="CERT_COLUMNS" :data="certs" :bordered="false" :pagination="false" :scroll-x="972" />
        <div v-if="!certs.length" class="faint small" style="padding:14px 0">暂无证件，点「新增证件」添加第一份</div>
      </n-drawer-content>
    </n-drawer>

    <n-modal :mask-closable="false" v-model:show="showCertForm" preset="card" :title="cf.id ? '编辑证件' : '新增证件'" style="width:520px;border-radius:16px">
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

<style scoped>
:deep(.row-flash td) { animation: rowFlash 2.8s ease-out; }
@keyframes rowFlash { 0%, 55% { background: rgba(64, 152, 104, .18); } 100% { background: transparent; } }
</style>
