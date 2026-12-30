import { createRouter, createWebHistory } from 'vue-router'

const routes = [
  { path: '/login', name: 'login', component: () => import('./views/Login.vue'), meta: { public: true } },
  {
    path: '/',
    component: () => import('./views/Layout.vue'),
    children: [
      { path: '', name: 'home', component: () => import('./views/Dashboard.vue'), meta: { title: '工作台' } },
      { path: 'projects', name: 'projects', component: () => import('./views/Projects.vue'), meta: { perm: 'project:view', title: '项目台账' } },
      { path: 'projects/:id', name: 'project-detail', component: () => import('./views/ProjectDetail.vue'), meta: { perm: 'project:view', title: '项目详情' } },
      { path: 'contracts', name: 'contracts', component: () => import('./views/Contracts.vue'), meta: { perm: 'contract:view', title: '合同台账' } },
      { path: 'contracts/:id', name: 'contract-detail', component: () => import('./views/ContractDetail.vue'), meta: { perm: 'contract:view', title: '合同详情' } },
      { path: 'fees', name: 'fees', component: () => import('./views/Fees.vue'), meta: { perm: 'fee:view', title: '收费台账' } },
      { path: 'bids', name: 'bids', component: () => import('./views/Bids.vue'), meta: { perm: 'bid:view', title: '投标台账' } },
      { path: 'bids/:id', name: 'bid-detail', component: () => import('./views/BidDetail.vue'), meta: { perm: 'bid:view', title: '投标详情' } },
      { path: 'forms', name: 'forms', component: () => import('./views/Forms.vue'), meta: { perm: 'form:view', title: '流程模板' } },
      { path: 'library', name: 'library', component: () => import('./views/Library.vue'), meta: { perm: 'library:view', title: '资料库' } },
      { path: 'members', name: 'members', component: () => import('./views/Members.vue'), meta: { perm: 'member:manage', title: '成员管理' } },
      { path: 'members/:id', name: 'member-detail', component: () => import('./views/MemberDetail.vue'), meta: { perm: ['member:view', 'member:manage'], title: '人员详情' } },
      { path: 'report-gen', name: 'report-gen', component: () => import('./views/ReportGen.vue'), meta: { perm: 'report:generate', title: '报告生成' } },
      { path: 'stats', name: 'stats', component: () => import('./views/Stats.vue'), meta: { perm: 'stats:view', title: '统计分析' } },
      { path: 'fee-calc', name: 'fee-calc', component: () => import('./views/FeeCalc.vue'), meta: { perm: 'feecalc:use', title: '收费测算' } },
      { path: 'settings', name: 'settings', component: () => import('./views/Settings.vue'), meta: { perm: ['dept:manage','user:manage','role:manage','menu:manage','settings:dict'], title: '基础设置' } },
      { path: 'profile', name: 'profile', component: () => import('./views/Profile.vue'), meta: { title: '个人中心' } }
    ]
  },
  { path: '/:pathMatch(.*)*', redirect: '/' }
]

const router = createRouter({ history: createWebHistory(), routes })

router.beforeEach((to) => {
  const token = localStorage.getItem('cloudfri_token')
  const guest = sessionStorage.getItem('cloudfri_guest') === '1'
  if (!to.meta.public && !token && !guest) return { name: 'login' }
  if (to.name === 'login' && (token || guest)) return { name: 'home' }
  // 按权限码拦截：无权限输网址也进不去（访客按演示权限放行，成员管理/基础设置访客无权限）
  if (to.meta.perm) {
    const need = Array.isArray(to.meta.perm) ? to.meta.perm : [to.meta.perm]
    if (guest) {
      const guestPerms = ['project:view','contract:view','fee:view','bid:view','form:view','library:view','report:generate','stats:view','feecalc:use','member:view']
      if (!need.some(c => guestPerms.includes(c))) return { name: 'home' }
    } else {
      let u = null
      try { u = JSON.parse(localStorage.getItem('cloudfri_user') || 'null') } catch { u = null }
      const ok = u?.isSuperAdmin || u?.role === 'Admin' || need.some(c => (u?.permissions || []).includes(c))
      if (!ok) return { name: 'home' }
    }
  }
  return true
})

export default router
