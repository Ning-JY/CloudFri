<script setup>
import { ref, computed, onMounted } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { NButton, NDropdown, useMessage } from 'naive-ui'
import { useAuthStore } from '../stores/auth'
import { useThemeStore } from '../stores/theme'
import { useDicts } from '../stores/dicts'
import { useMenusStore } from '../stores/menus'
import { menuIcon } from '../menuIcons'
import { CHANGELOG } from '../data/changelog'
import api, { errMsg } from '../api'

const route = useRoute()
const router = useRouter()
const auth = useAuthStore()
const theme = useThemeStore()
useDicts().load() // 全站字典预加载（各页下拉统一读字典 store）
const menus = useMenusStore()
onMounted(() => { auth.fetchProfile(); menus.load() }) // 拉个人资料（左下角头像）+ 菜单表驱动的侧栏菜单
const message = useMessage()
const collapsed = ref(false)

// 兜底菜单：菜单表接口拉不到时用（与种子菜单一致）；正常情况下侧栏由菜单表驱动（设置-菜单管理可改名/排序/显隐/分组）
const NAV_FALLBACK = [
  { group: '工作', items: [
    { label: '工作台', path: '/', icon: 'home' },
    { label: '项目台账', path: '/projects', icon: 'list', perm: 'project:view' },
    { label: '合同台账', path: '/contracts', icon: 'contract', perm: 'contract:view' },
    { label: '投标台账', path: '/bids', icon: 'target', perm: 'bid:view' },
    { label: '收费台账', path: '/fees', icon: 'fee', perm: 'fee:view' }
  ] },
  { group: '办公', items: [
    { label: '流程模板', path: '/forms', icon: 'form', perm: 'form:view' },
    { label: '资料库', path: '/library', icon: 'library', perm: 'library:view' },
    { label: '成员管理', path: '/members', icon: 'members', perm: 'member:manage' },
    { label: '报告生成', path: '/report-gen', icon: 'report', perm: 'report:generate' }
  ] },
  { group: '分析', items: [
    { label: '统计分析', path: '/stats', icon: 'stats', perm: 'stats:view' },
    { label: '收费测算', path: '/fee-calc', icon: 'calc', perm: 'feecalc:use' }
  ] },
  { group: '系统', items: [
    { label: '基础设置', path: '/settings', icon: 'settings', perm: ['dept:manage','user:manage','role:manage','menu:manage','settings:dict'] }
  ] }
]

// 当前路由对应的菜单路径（详情页归到其台账菜单高亮）
const activePath = computed(() => {
  if (route.path.startsWith('/projects')) return '/projects'
  if (route.path.startsWith('/contracts')) return '/contracts'
  if (route.path.startsWith('/bids')) return '/bids'
  if (route.path.startsWith('/members')) return '/members'
  return route.path
})
// 侧栏分组：优先菜单表（服务端已按权限/显隐过滤）；拉不到时用兜底菜单并在前端按权限过滤
const navGroups = computed(() => {
  if (menus.tree) {
    return menus.tree.map(node => node.type === '目录'
      ? { group: node.name, items: (node.children || []).map(c => ({ label: c.name, path: c.path, icon: c.icon })) }
      : { group: '', items: [{ label: node.name, path: node.path, icon: node.icon }] })
      .filter(g => g.items.length)
  }
  return NAV_FALLBACK
    .map(g => ({ ...g, items: g.items.filter(i => !i.perm || auth.hasPerm(...[].concat(i.perm))) }))
    .filter(g => g.items.length)
})
const title = computed(() => route.meta.title || '工作台')

const showPwd = ref(false)
const pwdForm = ref({ oldPassword: '', newPassword: '' })
async function changePwd() {
  try {
    await api.post('/auth/change-password', pwdForm.value)
    message.success('密码已修改')
    showPwd.value = false
    pwdForm.value = { oldPassword: '', newPassword: '' }
  } catch (e) { message.error(errMsg(e)) }
}
function logout() { auth.logout(); router.push('/login') }

const userOptions = computed(() => auth.guest
  ? [
      { label: '个人中心', key: 'profile' },
      { label: '退出访客模式', key: 'logout' }
    ]
  : [
      { label: '个人中心', key: 'profile' },
      { label: '修改密码', key: 'pwd' },
      { label: '退出登录', key: 'logout' }
    ])
function onUserSelect(key) {
  if (key === 'profile') router.push('/profile')
  else if (key === 'pwd') showPwd.value = true
  else logout()
}

// 历史版本更新记录（点侧边栏版本号打开；数据在 data/changelog.js，最新在最上面）
const showLog = ref(false)
const today = new Date().toLocaleDateString('zh-CN', { year: 'numeric', month: 'long', day: 'numeric', weekday: 'long' })
</script>

<template>
  <div class="app-shell">
   <div class="app-frame">
    <aside class="side" :class="{ collapsed }">
      <div class="brand">
        <div class="brand-logo"><img src="/logo.png" alt="宜宾规划设计咨询集团" /></div>
        <div class="brand-t"><b>造价管理系统</b><span>宜宾规划设计咨询集团</span></div>
      </div>
      <nav>
        <template v-for="g in navGroups" :key="g.group || 'root'">
          <div v-if="g.group" class="nav-t">{{ g.group }}</div>
          <a v-for="it in g.items" :key="it.path" class="nav-a" :class="{ on: activePath === it.path }"
             @click="router.push(it.path)">
            <svg width="17" height="17" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" style="flex:none" v-html="menuIcon(it.icon)"></svg>
            <span class="nav-label">{{ it.label }}</span>
          </a>
        </template>
      </nav>
      <div class="side-foot">
        <div class="side-ver"><span class="cl ver-link" @click="showLog = true" title="查看历史版本更新记录">造价管理系统 v1.3</span></div>
        <button class="collapse-btn" @click="collapsed = !collapsed" :title="collapsed ? '展开侧边栏' : '收起侧边栏'">
          <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round"><path :d="collapsed ? 'M9.5 5.5L16 12l-6.5 6.5' : 'M14.5 5.5L8 12l6.5 6.5'" /></svg>
          <span class="cl">{{ collapsed ? '' : '收起侧边栏' }}</span>
        </button>
      </div>
      <div class="side-user" @click="router.push('/profile')" title="个人中心" style="cursor:pointer">
        <img :src="auth.avatarUrl" alt="" />
        <div class="user-meta">
          <b>{{ auth.displayName }}</b>
          <span>{{ auth.roleNames }}</span>
        </div>
        <NDropdown :options="userOptions" @select="onUserSelect" trigger="click" @click.stop>
          <NButton quaternary circle size="small" style="margin-left:auto" @click.stop>···</NButton>
        </NDropdown>
      </div>
    </aside>

    <div class="main">
      <div class="topbar">
        <h1>{{ title }}</h1>
        <div style="flex:1"></div>
        <button class="theme-btn" @click="theme.toggle()" :title="theme.dark ? '切换到浅色模式' : '切换到深色模式'">
          <svg v-if="theme.dark" viewBox="0 0 24 24" width="17" height="17" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><circle cx="12" cy="12" r="4"/><path d="M12 2v2M12 20v2M4.9 4.9l1.4 1.4M17.7 17.7l1.4 1.4M2 12h2M20 12h2M4.9 19.1l1.4-1.4M17.7 6.3l1.4-1.4"/></svg>
          <svg v-else viewBox="0 0 24 24" width="17" height="17" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M21 12.8A9 9 0 1 1 11.2 3a7 7 0 0 0 9.8 9.8z"/></svg>
        </button>
        <n-tag v-if="auth.guest" type="warning" size="small" :bordered="false">访客模式 · 数据不保存</n-tag>
        <span class="faint small">{{ auth.displayName }} · {{ auth.roleNames }}</span>
        <span class="topbar-date">{{ today }}</span>
      </div>
      <div class="content-scroll"><router-view /></div>
    </div>
   </div>

    <n-modal :mask-closable="false" v-model:show="showLog" preset="card" title="历史版本更新记录" style="width:620px;max-width:94vw;border-radius:16px">
      <div style="max-height:62vh;overflow:auto;padding-right:4px">
        <div v-for="(e, i) in CHANGELOG" :key="e.version" :style="i ? 'margin-top:20px;padding-top:16px;border-top:1px solid var(--line-soft)' : ''">
          <div style="display:flex;align-items:center;gap:8px;flex-wrap:wrap">
            <n-tag size="small" type="success" :bordered="false"><b>{{ e.version }}</b></n-tag>
            <b style="font-size:14px">{{ e.title }}</b>
            <span class="faint small num">{{ e.date }}</span>
            <n-tag v-if="i === 0" size="tiny" type="warning" :bordered="false">当前版本</n-tag>
          </div>
          <ul style="margin:8px 0 0;padding-left:18px;line-height:1.85;font-size:13px;color:var(--sub)">
            <li v-for="it in e.items" :key="it">{{ it }}</li>
          </ul>
        </div>
      </div>
      <template #footer>
        <div style="display:flex;justify-content:flex-end"><n-button @click="showLog = false">关闭</n-button></div>
      </template>
    </n-modal>

    <n-modal :mask-closable="false" v-model:show="showPwd" preset="card" title="修改密码" style="width:420px;border-radius:16px">
      <n-form>
        <n-form-item label="原密码"><n-input v-model:value="pwdForm.oldPassword" type="password" show-password-on="click" /></n-form-item>
        <n-form-item label="新密码"><n-input v-model:value="pwdForm.newPassword" type="password" show-password-on="click" placeholder="至少 6 位" /></n-form-item>
      </n-form>
      <template #footer>
        <div style="display:flex;justify-content:flex-end;gap:10px">
          <n-button @click="showPwd = false">取消</n-button>
          <n-button type="primary" @click="changePwd">确认修改</n-button>
        </div>
      </template>
    </n-modal>
  </div>
</template>
