<script setup>
import { ref, computed, onMounted, h } from 'vue'
import { useRouter } from 'vue-router'
import { NButton, NTag, useMessage, useDialog } from 'naive-ui'
import api, { errMsg } from '../api'
import { avatarFor, iconBtn } from '../utils'
import { useAuthStore } from '../stores/auth'
import { useDicts } from '../stores/dicts'
import TableTools from '../components/TableTools.vue'
import { useMenusStore } from '../stores/menus'
import { menuIcon, MENU_ICON_OPTIONS } from '../menuIcons'
import Pager from '../components/Pager.vue'
import { usePager } from '../composables/usePager'

const pagerUsers = usePager()
const pagedUsers = computed(() => pagerUsers.slice(users.value))

const message = useMessage()
const dialog = useDialog()
const router = useRouter()
const auth = useAuthStore()
const menusStore = useMenusStore()
const tab = ref('depts')
const members = ref([])
const departments = ref([])
// 字典直接用全站 store：这里的增删/排序保存后刷新 store，全站下拉立即生效
const dictStore = useDicts()
const users = ref([])

async function loadAll() {
  const m = await api.get('/members?includeInactive=true')
  members.value = m.data
  const dp = await api.get('/departments?includeInactive=true')
  departments.value = dp.data
  await dictStore.load(true)
  if (auth.hasPerm('user:manage')) {
    const u = await api.get('/users')
    users.value = u.data
  }
  if (auth.hasPerm('role:manage', 'user:manage')) await loadRoles()
  if (auth.hasPerm('menu:manage')) await loadMenus()
}
onMounted(loadAll)

// 成员名单已迁至侧栏「成员管理」页（Members.vue，含证件档案）；此处仅加载成员数据供部门成员弹窗与账号关联选择用

// 部门
const showDept = ref(false)
const deptForm = ref({})
// 一级部门选项（上级部门下拉）：无上级 = 一级；编辑已有子部门的一级时不让改上级（后端也校验）
const parentOptions = computed(() => [
  { label: '无（作为一级部门）', value: null },
  ...departments.value.filter(d => !d.parentId && d.id !== deptForm.value.id)
    .map(d => ({ label: d.name, value: d.id }))
])
function openDept(d, parent = null) {
  deptForm.value = d
    ? { id: d.id, name: d.name, sort: d.sort, parentId: d.parentId ?? null }
    : { name: '', sort: departments.value.length + 1, parentId: parent ? parent.id : null }
  showDept.value = true
}
async function saveDept() {
  if (!deptForm.value.name || !deptForm.value.name.trim()) { message.warning('请填写部门名称'); return }
  try {
    if (deptForm.value.id) await api.put('/departments/' + deptForm.value.id, deptForm.value)
    else await api.post('/departments', deptForm.value)
    message.success('已保存'); showDept.value = false; loadAll()
  } catch (e) { message.error(errMsg(e)) }
}
async function toggleDept(d) {
  const { data } = await api.post(`/departments/${d.id}/toggle-active`)
  message.success(data.isActive ? '已启用' : '已停用'); loadAll()
}
// 部门成员列表：点成员数打开弹窗，弹窗里点成员 → 跳到成员名单并定位高亮该行
const showDeptMembers = ref(false)
const deptTarget = ref(null)
const deptMembersList = computed(() => {
  if (!deptTarget.value) return []
  return members.value
    .filter(m => (m.departments || []).some(d => d.id === deptTarget.value.id))
    .map(m => ({ m, link: m.departments.find(d => d.id === deptTarget.value.id) }))
    .sort((a, b) => (b.link.isPrimary - a.link.isPrimary) || (a.m.sort - b.m.sort))
})
function openDeptMembers(d) { deptTarget.value = d; showDeptMembers.value = true }
// 点成员 → 跳到侧栏「成员管理」页并定位高亮该成员（hl 参数由 Members.vue 处理）
function gotoMember(m) {
  showDeptMembers.value = false
  router.push({ path: '/members', query: { hl: m.id } })
}
const DEPT_COLUMNS = [
  { title: '部门名称', key: 'name', render: (r) => h('span', { style: r.parentId ? 'padding-left:26px;display:inline-flex;align-items:center;gap:6px' : 'display:inline-flex;align-items:center;gap:6px' }, [
      h('span', { style: 'color:var(--faint)' }, r.parentId ? '└' : ''),
      h('b', r.name),
      h(NTag, { size: 'tiny', bordered: false, type: r.parentId ? 'default' : 'success' }, () => r.parentId ? '二级' : '一级')
    ]) },
  { title: '排序', key: 'sort', width: 80 },
  { title: '成员数', key: 'memberCount', width: 110, render: (r) => h(NButton, { text: true, type: 'primary', size: 'small', onClick: () => openDeptMembers(r) }, () => r.memberCount + ' 人 ›') },
  { title: '状态', key: 'isActive', width: 90, exportValue: (r) => r.isActive ? '启用' : '已停用', render: (r) => h(NTag, { size: 'small', type: r.isActive ? 'success' : 'default', bordered: false }, () => r.isActive ? '启用' : '已停用') },
  ...(auth.hasPerm('dept:manage') ? [{ title: '操作', key: 'act', width: 150, exportValue: () => '', render: (r) => h('div', { style: 'display:flex' }, [
    ...(!r.parentId ? [iconBtn('plus', 'blue', '新增下级部门', () => openDept(null, r))] : []),
    iconBtn('pencil', 'green', '编辑', () => openDept(r)),
    iconBtn('power', r.isActive ? 'orange' : 'green', r.isActive ? '停用' : '启用', () => toggleDept(r))
  ]) }] : [])
]

// 字典
const GROUP_NAMES = { BizType: '业务类型', ProfessionalType: '专业类型', ProjectStatus: '项目状态', ContractType: '合同类型', TeamRole: '团队角色', DocCategory: '项目资料分类', LibCategory: '资料库分类', CertCategory: '证件类别', SealType: '用章类型', SealRole: '用章角色' }
const showDict = ref(false)
const df = ref({})
function openDict(group) { df.value = { group, name: '', sort: dictStore.rows(group).length + 1 }; showDict.value = true }
async function saveDict() {
  try {
    await api.post('/dicts', df.value)
    message.success('已添加'); showDict.value = false; await dictStore.load(true)
  } catch (e) { message.error(errMsg(e)) }
}
async function delDict(d) {
  await api.delete('/dicts/' + d.id)
  message.success('已停用'); await dictStore.load(true)
}
// 拖动排序：拖到目标行放下 → 按新顺序调 reorder 保存（Sort 重写为 1..n，全站下拉顺序随之变）
const dragCtx = ref(null)
function dragStart(g, i) { dragCtx.value = { g, i } }
async function dragDrop(g, i) {
  if (!dragCtx.value || dragCtx.value.g !== g || dragCtx.value.i === i) { dragCtx.value = null; return }
  const list = [...dictStore.rows(g)]
  const [moved] = list.splice(dragCtx.value.i, 1)
  list.splice(i, 0, moved)
  dragCtx.value = null
  try {
    await api.post('/dicts/reorder', { group: g, ids: list.map(x => x.id) })
    await dictStore.load(true)
    message.success('顺序已保存')
  } catch (e) { message.error(errMsg(e)) }
}

// 用户（管理员）
const showUser = ref(false)
const uf = ref({})
function openUser() { uf.value = { userName: '', password: '', displayName: '', role: 'Member', memberId: null, roleIds: [] }; showUser.value = true }
async function saveUser() {
  try {
    await api.post('/users', uf.value)
    message.success('账号已创建'); showUser.value = false; loadAll()
  } catch (e) { message.error(errMsg(e)) }
}
const showUserEdit = ref(false)
const ef = ref({})
function openUserEdit(u) { ef.value = { id: u.id, userName: u.userName, displayName: u.displayName, role: u.role, memberId: u.memberId ?? null, roleIds: [...(u.roleIds || [])] }; showUserEdit.value = true }
async function saveUserEdit() {
  try {
    await api.put('/users/' + ef.value.id, { displayName: ef.value.displayName, role: ef.value.role, memberId: ef.value.memberId, roleIds: ef.value.roleIds })
    message.success('已保存'); showUserEdit.value = false; loadAll()
  } catch (e) { message.error(errMsg(e)) }
}
async function resetPwd(u) {
  const pwd = '123456'
  dialog.info({ title: '重置密码', content: `将 ${u.userName} 的密码重置为 ${pwd}（请提醒其登录后立即修改）？`, positiveText: '重置', negativeText: '取消',
    onPositiveClick: async () => { await api.post(`/users/${u.id}/reset-password`, { password: pwd }); message.success('已重置') } })
}
async function toggleUser(u) { await api.post(`/users/${u.id}/toggle-active`); loadAll() }

// ---------- 角色权限 ----------
const roles = ref([])
const permCatalog = ref([])
const roleTarget = ref(null)
const roleChecked = ref([])
const roleScope = ref(3)
const DATA_SCOPE_OPTIONS = [
  { label: '全部数据', value: 1 },
  { label: '本部门及下级', value: 2 },
  { label: '本部门', value: 3 }
]
async function loadRoles() {
  try {
    const { data } = await api.get('/roles')
    roles.value = data
    if (auth.hasPerm('role:manage') && !permCatalog.value.length) {
      const c = await api.get('/roles/permissions')
      permCatalog.value = c.data
    }
    if (!roleTarget.value && roles.value.length) selectRole(roles.value[0])
    else if (roleTarget.value) {
      const fresh = roles.value.find(r => r.id === roleTarget.value.id)
      if (fresh) selectRole(fresh)
    }
  } catch { /* 无权限时静默 */ }
}
function selectRole(r) {
  roleTarget.value = r
  roleChecked.value = [...(r.permissions || [])]
  roleScope.value = r.dataScope ?? 3
}
const roleOptions = computed(() => roles.value.map(r => ({ label: r.name, value: r.id })))
const showRole = ref(false)
const rf = ref({})
function openRole(r) {
  rf.value = r ? { id: r.id, name: r.name, remark: r.remark || '', sort: r.sort, dataScope: r.dataScope ?? 3 } : { name: '', remark: '', sort: roles.value.length + 1, dataScope: 3 }
  showRole.value = true
}
async function saveRole() {
  if (!rf.value.name || !rf.value.name.trim()) { message.warning('请填写角色名称'); return }
  try {
    if (rf.value.id) await api.put('/roles/' + rf.value.id, { ...rf.value, permissions: roleTarget.value?.id === rf.value.id ? roleChecked.value : (roles.value.find(r => r.id === rf.value.id)?.permissions || []), dataScope: roles.value.find(r => r.id === rf.value.id)?.dataScope })
    else await api.post('/roles', { ...rf.value, permissions: [], dataScope: rf.value.dataScope ?? 3 })
    message.success('已保存'); showRole.value = false; await loadRoles()
  } catch (e) { message.error(errMsg(e)) }
}
async function saveRolePerms() {
  if (!roleTarget.value) return
  try {
    await api.put('/roles/' + roleTarget.value.id, {
      name: roleTarget.value.name, remark: roleTarget.value.remark, sort: roleTarget.value.sort,
      permissions: roleChecked.value, dataScope: roleScope.value
    })
    message.success('权限已保存，相关账号重新登录后生效')
    await loadRoles()
  } catch (e) { message.error(errMsg(e)) }
}
function delRole(r) {
  dialog.warning({
    title: '删除角色', content: `删除角色「${r.name}」？`, positiveText: '删除', negativeText: '取消',
    onPositiveClick: async () => {
      try {
        await api.delete('/roles/' + r.id)
        message.success('已删除')
        if (roleTarget.value?.id === r.id) roleTarget.value = null
        await loadRoles()
      } catch (e) { message.error(errMsg(e)) }
    }
  })
}
function togglePermGroup(group, checked) {
  const codes = group.items.map(i => i.code)
  roleChecked.value = checked
    ? [...new Set([...roleChecked.value, ...codes])]
    : roleChecked.value.filter(c => !codes.includes(c))
}


// ---------- 菜单管理（菜单表驱动侧栏：改名/图标/排序/显隐/分组；系统菜单不可删可隐藏） ----------
const menus = ref([])
async function loadMenus() {
  try {
    const { data } = await api.get('/menus')
    menus.value = data
  } catch { menus.value = [] }
}
// 树形平铺：根级按 sort，目录子菜单紧随其后
const menuRows = computed(() => {
  const roots = menus.value.filter(m => !m.parentId).sort((a, b) => a.sort - b.sort || a.id - b.id)
  const rows = []
  for (const r of roots) {
    rows.push({ ...r, depth: 0 })
    if (r.type === '目录') {
      menus.value.filter(m => m.parentId === r.id).sort((a, b) => a.sort - b.sort || a.id - b.id)
        .forEach(c => rows.push({ ...c, depth: 1 }))
    }
  }
  // 父目录被删等异常情况的孤儿菜单兜底展示
  const shown = new Set(rows.map(r => r.id))
  menus.value.filter(m => !shown.has(m.id)).forEach(m => rows.push({ ...m, depth: 1 }))
  return rows
})
const showMenu = ref(false)
const menuForm = ref({})
const menuParentOptions = computed(() => [
  { label: '无（根级）', value: null },
  ...menus.value.filter(m => m.type === '目录').map(m => ({ label: m.name, value: m.id }))
])
function openMenu(m) {
  menuForm.value = m
    ? { id: m.id, name: m.name, icon: m.icon || 'file', sort: m.sort, visible: m.visible, parentId: m.parentId ?? null, type: m.type, path: m.path, isSystem: m.isSystem }
    : { name: '', icon: 'folder', sort: menus.value.filter(x => !x.parentId).length + 1, visible: true, parentId: null, type: '目录' }
  showMenu.value = true
}
async function saveMenu() {
  if (!menuForm.value.name || !menuForm.value.name.trim()) { message.warning('请填写名称'); return }
  try {
    const body = { name: menuForm.value.name, icon: menuForm.value.icon, sort: menuForm.value.sort, visible: menuForm.value.visible, parentId: menuForm.value.type === '目录' ? null : menuForm.value.parentId }
    if (menuForm.value.id) await api.put('/menus/' + menuForm.value.id, body)
    else await api.post('/menus', body)
    message.success('已保存，侧栏已刷新'); showMenu.value = false
    await loadMenus(); menusStore.load()
  } catch (e) { message.error(errMsg(e)) }
}
async function toggleMenuVisible(m) {
  try {
    await api.put('/menus/' + m.id, { name: m.name, icon: m.icon, sort: m.sort, visible: !m.visible, parentId: m.parentId ?? null })
    await loadMenus(); menusStore.load()
  } catch (e) { message.error(errMsg(e)) }
}
// 上移/下移：与同级相邻项交换 sort（同 sort 时先按当前顺序重排同级 sort 再交换）
async function moveMenu(m, dir) {
  const siblings = menus.value.filter(x => (x.parentId ?? null) === (m.parentId ?? null))
    .sort((a, b) => a.sort - b.sort || a.id - b.id)
  const idx = siblings.findIndex(x => x.id === m.id)
  const swap = siblings[idx + dir]
  if (!swap) return
  try {
    const ordered = [...siblings]
    ;[ordered[idx], ordered[idx + dir]] = [ordered[idx + dir], ordered[idx]]
    for (let i = 0; i < ordered.length; i++) {
      const x = ordered[i]
      if (x.sort !== i + 1) {
        await api.put('/menus/' + x.id, { name: x.name, icon: x.icon, sort: i + 1, visible: x.visible, parentId: x.parentId ?? null })
      }
    }
    await loadMenus(); menusStore.load()
  } catch (e) { message.error(errMsg(e)) }
}
function delMenu(m) {
  dialog.warning({
    title: '删除目录', content: `删除目录「${m.name}」？`, positiveText: '删除', negativeText: '取消',
    onPositiveClick: async () => {
      try {
        await api.delete('/menus/' + m.id)
        message.success('已删除'); await loadMenus(); menusStore.load()
      } catch (e) { message.error(errMsg(e)) }
    }
  })
}
const MENU_COLUMNS = [
  { title: '名称', key: 'name', render: (r) => h('span', { style: `padding-left:${r.depth * 26}px;display:inline-flex;align-items:center;gap:7px;${r.visible ? '' : 'opacity:.45'}` }, [
      h('svg', { width: 16, height: 16, viewBox: '0 0 24 24', fill: 'none', stroke: 'currentColor', 'stroke-width': 2, 'stroke-linecap': 'round', 'stroke-linejoin': 'round', innerHTML: menuIcon(r.icon) }),
      h(r.type === '目录' ? 'b' : 'span', r.name),
      h(NTag, { size: 'tiny', bordered: false, type: r.type === '目录' ? 'success' : 'default' }, () => r.type),
      r.isSystem ? h(NTag, { size: 'tiny', bordered: false, type: 'info' }, () => '系统') : null,
      r.visible ? null : h(NTag, { size: 'tiny', bordered: false, type: 'warning' }, () => '已隐藏')
    ]) },
  { title: '路径', key: 'path', width: 150, render: (r) => r.path || '—' },
  { title: '权限码', key: 'permission', width: 220, ellipsis: { tooltip: true }, render: (r) => r.permission || '全员可见' },
  { title: '排序', key: 'sort', width: 70 },
  { title: '操作', key: 'act', width: 210, render: (r) => h('div', { style: 'display:flex;align-items:center;gap:2px' }, [
      iconBtn('chevron-up', 'blue', '上移', () => moveMenu(r, -1)),
      iconBtn('chevron-down', 'blue', '下移', () => moveMenu(r, 1)),
      iconBtn(r.visible ? 'eye' : 'eye-off', 'orange', r.visible ? '隐藏' : '显示', () => toggleMenuVisible(r)),
      iconBtn('pencil', 'green', '编辑', () => openMenu(r)),
      ...(!r.isSystem ? [iconBtn('trash', 'red', '删除目录', () => delMenu(r))] : [])
    ]) }
]

const USER_COLUMNS = [
  { title: '用户名', key: 'userName' },
  { title: '显示名', key: 'displayName' },
  { title: '角色', key: 'roles', width: 220, exportValue: (r) => (r.roles || []).join('、'),
    render: (r) => h('span', { style: 'display:inline-flex;flex-wrap:wrap;gap:4px' },
      (r.roles && r.roles.length ? r.roles : [r.role === 'Admin' ? '管理员' : '成员'])
        .map(n => h(NTag, { size: 'small', bordered: false, type: n === '超级管理员' ? 'success' : 'default' }, () => n))) },
  { title: '状态', key: 'isActive', width: 90, exportValue: (r) => r.isActive ? '启用' : '停用', render: (r) => r.isActive ? '启用' : '停用' },
  { title: '最后登录', key: 'lastLoginAt', width: 180, exportValue: (r) => r.lastLoginAt ? String(r.lastLoginAt).replace('T', ' ').slice(0, 16) + (r.lastLoginIp ? '（' + r.lastLoginIp + '）' : '') : '从未登录', render: (r) => r.lastLoginAt
      ? h('div', [h('div', { class: 'num mut' }, String(r.lastLoginAt).replace('T', ' ').slice(0, 16)), h('div', { class: 'psub' }, r.lastLoginIp || '')])
      : h('span', { class: 'faint' }, '从未登录') },
  { title: '操作', key: 'act', width: 140, exportValue: () => '', render: (r) => h('div', { style: 'display:flex' }, [
    iconBtn('pencil', 'green', '编辑', () => openUserEdit(r)),
    iconBtn('key', 'violet', '重置密码', () => resetPwd(r)),
    iconBtn('power', r.isActive ? 'orange' : 'green', r.isActive ? '停用' : '启用', () => toggleUser(r))
  ]) }
]
const userVisibleKeys = ref(USER_COLUMNS.map(c => c.key))
const userColumns = computed(() => USER_COLUMNS.filter(c => userVisibleKeys.value.includes(c.key)))
</script>

<template>
  <div>
    <div class="card" style="padding:10px 14px">
      <n-tabs v-model:value="tab" type="segment" style="max-width:960px">
        <n-tab name="depts">部门管理</n-tab>
        <n-tab name="dicts">字典维护</n-tab>
        <n-tab name="users" v-if="auth.hasPerm('user:manage')">账号管理</n-tab>
        <n-tab name="roles" v-if="auth.hasPerm('role:manage')">角色权限</n-tab>
        <n-tab name="menus" v-if="auth.hasPerm('menu:manage')">菜单管理</n-tab>
      </n-tabs>
    </div>

    <div class="card" v-if="tab === 'depts'">
      <div class="card-h"><h3>部门管理</h3><div class="sp"></div><span class="small faint">两级部门：一级下挂二级；成员可属于多个部门，其中一个为主部门</span>
        <n-button v-if="auth.hasPerm('dept:manage')" type="primary" size="small" @click="openDept(null)">+ 新增一级部门</n-button></div>
      <n-data-table table-layout="fixed" :columns="DEPT_COLUMNS" :data="departments" :bordered="false" :pagination="false" />
      <div v-if="!departments.length" class="faint small" style="padding:8px 0">暂无部门</div>
    </div>

    <div class="card" v-if="tab === 'dicts'">
      <div class="card-h"><h3>字典维护</h3><div class="sp"></div><span class="small faint">下拉选项的顺序 = 拖动后的顺序，保存后全站生效</span></div>
      <div style="display:grid;grid-template-columns:repeat(auto-fill,minmax(300px,1fr));gap:16px">
        <div v-for="(label, g) in GROUP_NAMES" :key="g" style="border:1px solid var(--line-soft);border-radius:12px;padding:12px 14px">
          <div style="display:flex;align-items:center;margin-bottom:8px"><b style="font-size:13.5px">{{ label }}</b><div style="flex:1"></div>
            <n-button v-if="auth.hasPerm('settings:dict')" size="tiny" @click="openDict(g)">+ 添加</n-button></div>
          <div>
            <div v-for="(d, i) in dictStore.rows(g)" :key="d.id" class="dict-row" :draggable="auth.hasPerm('settings:dict')"
              @dragstart="dragStart(g, i)" @dragover.prevent @drop="dragDrop(g, i)">
              <svg class="grip" viewBox="0 0 24 24" fill="currentColor"><circle cx="9" cy="6" r="1.7"/><circle cx="15" cy="6" r="1.7"/><circle cx="9" cy="12" r="1.7"/><circle cx="15" cy="12" r="1.7"/><circle cx="9" cy="18" r="1.7"/><circle cx="15" cy="18" r="1.7"/></svg>
              <span style="flex:1">{{ d.name }}</span>
              <button v-if="auth.hasPerm('settings:dict')" class="icbtn b-red" title="停用" @click="delDict(d)"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><polyline points="3 6 5 6 21 6"/><path d="M19 6v14a2 2 0 0 1-2 2H7a2 2 0 0 1-2-2V6m3 0V4a2 2 0 0 1 2-2h4a2 2 0 0 1 2 2v2"/></svg></button>
            </div>
            <span v-if="!dictStore.rows(g).length" class="faint small">无</span>
          </div>
        </div>
      </div>
    </div>

    <div class="card" v-if="tab === 'users' && auth.hasPerm('user:manage')">
      <div class="card-h"><h3>账号管理</h3><div class="sp"></div>
        <TableTools v-model="userVisibleKeys" :cols="USER_COLUMNS" :rows="users" filename="账号管理" storage-key="users" />
        <n-button type="primary" size="small" @click="openUser">+ 新建账号</n-button></div>
      <n-data-table table-layout="fixed" :columns="userColumns" :data="pagedUsers" :bordered="false" :pagination="false" />
      <Pager v-model:page="pagerUsers.page.value" v-model:page-size="pagerUsers.pageSize.value" :total="users.length" />
    </div>

    <div class="card" v-if="tab === 'roles' && auth.hasPerm('role:manage')">
      <div class="card-h"><h3>角色权限</h3><div class="sp"></div>
        <span class="small faint">勾选权限码后保存；账号重新登录后生效。数据范围按部门隔离项目/合同/投标/资料库（收费与统计跟随），多角色取最大范围；未挂部门的账号看不到业务数据（全部范围角色除外）。超级管理员拥有全部权限、不可修改</span>
        <n-button type="primary" size="small" @click="openRole(null)">+ 新增角色</n-button></div>
      <div style="display:grid;grid-template-columns:250px 1fr;gap:16px;align-items:start">
        <div>
          <div v-for="r in roles" :key="r.id" class="role-row" :class="{ on: roleTarget?.id === r.id }" @click="selectRole(r)">
            <div style="flex:1;min-width:0">
              <b style="font-size:13.5px">{{ r.name }}</b>
              <n-tag v-if="r.isSystem" size="tiny" type="success" :bordered="false" style="margin-left:6px">系统</n-tag>
              <div class="psub">{{ r.userCount }} 个账号 · {{ (r.permissions || []).length }} 项权限</div>
            </div>
            <template v-if="!r.isSystem">
              <button class="icbtn b-green" title="编辑角色" @click.stop="openRole(r)"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M17 3a2.83 2.83 0 1 1 4 4L7.5 20.5 2 22l1.5-5.5Z"/></svg></button>
              <button class="icbtn b-red" title="删除角色" @click.stop="delRole(r)"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><polyline points="3 6 5 6 21 6"/><path d="M19 6v14a2 2 0 0 1-2 2H7a2 2 0 0 1-2-2V6m3 0V4a2 2 0 0 1 2-2h4a2 2 0 0 1 2 2v2"/></svg></button>
            </template>
          </div>
        </div>
        <div v-if="roleTarget">
          <div style="display:flex;align-items:center;gap:8px;margin-bottom:10px">
            <b>{{ roleTarget.name }}</b>
            <span class="small faint">{{ roleTarget.remark || '' }}</span>
            <div style="flex:1"></div>
            <span class="small faint">数据范围</span>
            <n-select v-model:value="roleScope" :options="DATA_SCOPE_OPTIONS" :disabled="roleTarget.isSystem" size="small" style="width:150px" />
            <n-button v-if="!roleTarget.isSystem" type="primary" size="small" @click="saveRolePerms">保存权限</n-button>
          </div>
          <div v-for="g in permCatalog" :key="g.group" style="border:1px solid var(--line-soft);border-radius:12px;padding:10px 14px;margin-bottom:10px">
            <div style="display:flex;align-items:center;margin-bottom:6px">
              <b style="font-size:13.5px">{{ g.group }}</b><div style="flex:1"></div>
              <n-checkbox v-if="!roleTarget.isSystem" size="small"
                :checked="g.items.every(i => roleChecked.includes(i.code))"
                @update:checked="(v) => togglePermGroup(g, v)">全选</n-checkbox>
            </div>
            <n-checkbox-group v-model:value="roleChecked" :disabled="roleTarget.isSystem">
              <div style="display:grid;grid-template-columns:repeat(auto-fill,minmax(210px,1fr));gap:6px 14px">
                <n-checkbox v-for="i in g.items" :key="i.code" :value="i.code" :label="i.name" />
              </div>
            </n-checkbox-group>
          </div>
        </div>
      </div>
    </div>

    <div class="card" v-if="tab === 'menus' && auth.hasPerm('menu:manage')">
      <div class="card-h"><h3>菜单管理</h3><div class="sp"></div>
        <span class="small faint">侧栏由菜单表驱动：可改名、换图标、排序、显隐、移入目录；系统菜单不可删（可隐藏），无对应权限码的用户看不到该菜单</span>
        <n-button type="primary" size="small" @click="openMenu(null)">+ 新增目录</n-button></div>
      <n-data-table table-layout="fixed" :columns="MENU_COLUMNS" :data="menuRows" :bordered="false" :pagination="false" />
      <div v-if="!menuRows.length" class="faint small" style="padding:8px 0">暂无菜单</div>
    </div>

    <n-modal :mask-closable="false" v-model:show="showMenu" preset="card" :title="menuForm.id ? '编辑' + menuForm.type : '新增目录'" style="width:440px;max-width:94vw;border-radius:16px">
      <n-form label-placement="top">
        <n-form-item label="名称"><n-input v-model:value="menuForm.name" placeholder="菜单显示名称" /></n-form-item>
        <n-grid :cols="2" :x-gap="12">
          <n-form-item-gi label="图标">
            <div style="display:flex;align-items:center;gap:8px;width:100%">
              <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" v-html="menuIcon(menuForm.icon)"></svg>
              <n-select v-model:value="menuForm.icon" :options="MENU_ICON_OPTIONS" style="flex:1" />
            </div>
          </n-form-item-gi>
          <n-form-item-gi label="排序"><n-input-number v-model:value="menuForm.sort" style="width:100%" /></n-form-item-gi>
        </n-grid>
        <n-form-item v-if="menuForm.type === '菜单'" label="所属目录"><n-select v-model:value="menuForm.parentId" :options="menuParentOptions" /></n-form-item>
        <n-form-item label="侧栏显示"><n-switch v-model:value="menuForm.visible" /></n-form-item>
        <div v-if="menuForm.path" class="small faint">路径 {{ menuForm.path }}（系统定义，不可改）</div>
      </n-form>
      <template #footer><div style="display:flex;justify-content:flex-end;gap:10px">
        <n-button @click="showMenu = false">取消</n-button><n-button type="primary" @click="saveMenu">保存</n-button>
      </div></template>
    </n-modal>

    <n-modal :mask-closable="false" v-model:show="showRole" preset="card" :title="rf.id ? '编辑角色' : '新增角色'" style="width:420px;border-radius:16px">
      <n-form label-placement="top">
        <n-form-item label="角色名称"><n-input v-model:value="rf.name" placeholder="如：审核人员" /></n-form-item>
        <n-form-item label="说明"><n-input v-model:value="rf.remark" placeholder="角色用途说明" /></n-form-item>
        <n-grid :cols="2" :x-gap="12">
          <n-form-item-gi label="排序"><n-input-number v-model:value="rf.sort" style="width:100%" /></n-form-item-gi>
          <n-form-item-gi label="数据范围"><n-select v-model:value="rf.dataScope" :options="DATA_SCOPE_OPTIONS" /></n-form-item-gi>
        </n-grid>
      </n-form>
      <template #footer><div style="display:flex;justify-content:flex-end;gap:10px">
        <n-button @click="showRole = false">取消</n-button><n-button type="primary" @click="saveRole">保存</n-button>
      </div></template>
    </n-modal>

    <n-modal :mask-closable="false" v-model:show="showDept" preset="card" :title="deptForm.id ? '编辑部门' : '新增部门'" style="width:400px;border-radius:16px">
      <n-form label-placement="top">
        <n-form-item label="部门名称"><n-input v-model:value="deptForm.name" placeholder="如：工程咨询事业部" /></n-form-item>
        <n-form-item label="上级部门"><n-select v-model:value="deptForm.parentId" :options="parentOptions" /></n-form-item>
        <n-form-item label="排序"><n-input-number v-model:value="deptForm.sort" style="width:100%" /></n-form-item>
      </n-form>
      <template #footer><div style="display:flex;justify-content:flex-end;gap:10px">
        <n-button @click="showDept = false">取消</n-button><n-button type="primary" @click="saveDept">保存</n-button>
      </div></template>
    </n-modal>

    <n-modal :mask-closable="false" v-model:show="showDeptMembers" preset="card" :title="(deptTarget?.name || '') + ' · 成员'" style="width:460px;border-radius:16px">
      <div class="small faint" style="margin-bottom:8px">点击成员可跳转到成员名单中的位置</div>
      <div v-for="({ m, link }) in deptMembersList" :key="m.id" class="dict-row dept-member-row" @click="gotoMember(m)">
        <img :src="avatarFor(m)" style="width:30px;height:30px;border-radius:50%;object-fit:cover" />
        <b style="font-size:13.5px">{{ m.name }}</b>
        <n-tag v-if="link.isPrimary" size="tiny" type="success" :bordered="false">主部门</n-tag>
        <n-tag v-if="!m.isActive" size="tiny" :bordered="false">已停用</n-tag>
        <span style="flex:1"></span>
        <span class="small faint num">{{ m.phone || '' }}</span>
        <span class="dept-go">›</span>
      </div>
      <div v-if="!deptMembersList.length" class="faint small" style="padding:10px 0">该部门暂无成员</div>
    </n-modal>

    <n-modal :mask-closable="false" v-model:show="showDict" preset="card" title="添加字典项" style="width:400px;border-radius:16px">
      <n-form label-placement="top">
        <n-form-item :label="GROUP_NAMES[df.group] || df.group"><n-input v-model:value="df.name" placeholder="名称" /></n-form-item>
      </n-form>
      <template #footer><div style="display:flex;justify-content:flex-end;gap:10px">
        <n-button @click="showDict = false">取消</n-button><n-button type="primary" @click="saveDict">添加</n-button>
      </div></template>
    </n-modal>

    <n-modal :mask-closable="false" v-model:show="showUser" preset="card" title="新建账号" style="width:440px;border-radius:16px">
      <n-form label-placement="top">
        <n-form-item label="用户名"><n-input v-model:value="uf.userName" /></n-form-item>
        <n-form-item label="初始密码"><n-input v-model:value="uf.password" type="password" show-password-on="click" /></n-form-item>
        <n-grid :cols="2" :x-gap="12">
          <n-form-item-gi label="显示名"><n-input v-model:value="uf.displayName" /></n-form-item-gi>
          <n-form-item-gi label="角色（可多选）"><n-select v-model:value="uf.roleIds" multiple clearable :options="roleOptions" placeholder="不选默认普通成员" :max-tag-count="2" /></n-form-item-gi>
        </n-grid>
        <n-form-item label="关联成员"><n-select v-model:value="uf.memberId" clearable :options="members.filter(m => m.isActive).map(m => ({ label: m.name, value: m.id }))" /></n-form-item>
      </n-form>
      <template #footer><div style="display:flex;justify-content:flex-end;gap:10px">
        <n-button @click="showUser = false">取消</n-button><n-button type="primary" @click="saveUser">创建</n-button>
      </div></template>
    </n-modal>

    <n-modal :mask-closable="false" v-model:show="showUserEdit" preset="card" title="编辑账号" style="width:440px;border-radius:16px">
      <n-form label-placement="top">
        <n-form-item label="用户名"><n-input v-model:value="ef.userName" disabled /></n-form-item>
        <n-grid :cols="2" :x-gap="12">
          <n-form-item-gi label="显示名"><n-input v-model:value="ef.displayName" /></n-form-item-gi>
          <n-form-item-gi label="角色（可多选）"><n-select v-model:value="ef.roleIds" multiple clearable :options="roleOptions" placeholder="选择角色" :max-tag-count="2" /></n-form-item-gi>
        </n-grid>
        <n-form-item label="关联成员"><n-select v-model:value="ef.memberId" clearable :options="members.filter(m => m.isActive).map(m => ({ label: m.name, value: m.id }))" /></n-form-item>
      </n-form>
      <template #footer><div style="display:flex;justify-content:flex-end;gap:10px">
        <n-button @click="showUserEdit = false">取消</n-button><n-button type="primary" @click="saveUserEdit">保存</n-button>
      </div></template>
    </n-modal>
  </div>
</template>

<style scoped>
.role-row { display: flex; align-items: center; gap: 6px; padding: 9px 10px; border-radius: 10px; cursor: pointer; border: 1px solid transparent; }
.role-row:hover { background: #f2f6f2; }
.role-row.on { background: #e8f3ec; border-color: var(--line-soft); }
.dict-row { display: flex; align-items: center; gap: 8px; padding: 5px 8px; border-radius: 8px; font-size: 13px; }
.dict-row:hover { background: #f2f6f2; }
.dept-member-row { cursor: pointer; padding: 7px 8px; }
.dept-member-row .dept-go { color: var(--faint, #9db3a4); font-size: 16px; line-height: 1; }
.dict-row .grip { width: 15px; height: 15px; color: #b3beb5; cursor: grab; flex: 0 0 15px; }
</style>
