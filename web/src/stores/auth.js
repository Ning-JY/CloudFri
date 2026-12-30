import { defineStore } from 'pinia'
import api, { applyGuestAdapter } from '../api'
import { avatarFor } from '../utils'
import { GUEST_KEY, isGuest, resetGuestDb } from '../guest'

// 访客模式权限：保持演示现状（业务可增删改、确认收款），但无组织/系统管理权限（成员管理、基础设置菜单不显示）
export const GUEST_PERMISSIONS = [
  'project:view','project:create','project:edit','project:delete','project:export',
  'contract:view','contract:create','contract:edit','contract:delete','contract:export',
  'fee:view','fee:create','fee:edit','fee:delete','fee:confirm','fee:export',
  'bid:view','bid:create','bid:edit','bid:delete','bid:export',
  'library:view','library:create','library:edit','library:delete',
  'form:view','form:create','form:edit','form:delete',
  'report:generate','feecalc:use','stats:view','member:view'
]
const guestUser = () => ({ id: 0, userName: 'guest', displayName: '访客', role: 'Member', roles: ['访客'], roleIds: [], permissions: GUEST_PERMISSIONS, isSuperAdmin: false, hasDepartment: true, noDepartment: false })

export const useAuthStore = defineStore('auth', {
  state: () => ({
    token: localStorage.getItem('cloudfri_token') || '',
    user: JSON.parse(localStorage.getItem('cloudfri_user') || 'null')
      || (isGuest() ? guestUser() : null),
    profile: null, // 个人中心详情（GET /auth/profile）：含关联成员信息，左下角头像与个人中心共用
    guest: isGuest() // 访客模式（免登录演示）：数据只存浏览器内存，不落库
  }),
  getters: {
    // 兼容旧判断：超级管理员或旧 Admin 角色
    isAdmin: (s) => s.user?.isSuperAdmin || s.user?.role === 'Admin',
    permissions: (s) => s.user?.permissions || [],
    // 未挂部门且无全部范围角色：看不到业务数据（后端 noDepartment 标记），前端给提示；访客不受影响
    noDepartment: (s) => !s.guest && s.user?.noDepartment === true,
    roleNames: (s) => (s.user?.roles && s.user.roles.length ? s.user.roles.join('、') : (s.user?.role === 'Admin' ? '管理员' : '成员')),
    displayName: (s) => s.user?.displayName || s.user?.userName || '',
    // 实际头像：优先关联成员的头像（与成员名单/参与人员一致），未关联成员时按账号 id 取默认头像
    avatarUrl: (s) => {
      const m = s.profile?.member
      if (m) return avatarFor(m)
      return avatarFor({ id: s.user?.id || 1, gender: 'M' })
    }
  },
  actions: {
    // 权限判断：超级管理员全放行；传多个码为“或”关系
    hasPerm(...codes) {
      if (this.isAdmin) return true
      const perms = this.user?.permissions || []
      return codes.some(c => perms.includes(c))
    },
    async login(userName, password) {
      const { data } = await api.post('/auth/login', { userName, password })
      this.token = data.token
      this.user = data.user
      localStorage.setItem('cloudfri_token', data.token)
      localStorage.setItem('cloudfri_user', JSON.stringify(data.user))
      return data.user
    },
    async fetchProfile() {
      try {
        const { data } = await api.get('/auth/profile')
        this.applyProfile(data)
        return data
      } catch { return null }
    },
    // 保存个人资料后同步：profile + 顶部/左下角显示的 displayName
    applyProfile(data) {
      this.profile = data
      if (data && this.user && !this.guest) {
        this.user = { ...this.user, displayName: data.displayName || this.user.displayName,
          role: data.role ?? this.user.role, roles: data.roles ?? this.user.roles,
          roleIds: data.roleIds ?? this.user.roleIds, permissions: data.permissions ?? this.user.permissions,
          isSuperAdmin: data.isSuperAdmin ?? this.user.isSuperAdmin,
          hasDepartment: data.hasDepartment ?? this.user.hasDepartment,
          noDepartment: data.noDepartment ?? this.user.noDepartment }
        localStorage.setItem('cloudfri_user', JSON.stringify(this.user))
      }
    },
    // 进入访客模式：不登录、不加载真实数据，操作只存内存（guest.js 拦截全部接口）
    enterGuest() {
      sessionStorage.setItem(GUEST_KEY, '1')
      resetGuestDb()
      this.guest = true
      this.token = ''
      this.user = guestUser()
      this.profile = null
      applyGuestAdapter()
    },
    exitGuest() {
      sessionStorage.removeItem(GUEST_KEY)
      this.guest = false
      this.user = null
      this.profile = null
      resetGuestDb()
      applyGuestAdapter()
    },
    logout() {
      if (this.guest) { this.exitGuest(); return }
      this.token = ''
      this.user = null
      this.profile = null
      localStorage.removeItem('cloudfri_token')
      localStorage.removeItem('cloudfri_user')
    }
  }
})
