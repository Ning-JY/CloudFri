import { defineStore } from 'pinia'
import api from '../api'

// 侧栏菜单（菜单表驱动）：登录后拉 /menus/tree（服务端已按权限码与显隐过滤）；
// 菜单管理改完后调用 load() 刷新，侧栏立即生效。拉取失败时 Layout 用内置兜底菜单。
export const useMenusStore = defineStore('menus', {
  state: () => ({ tree: null, loading: false }),
  actions: {
    async load() {
      this.loading = true
      try {
        const { data } = await api.get('/menus/tree')
        this.tree = Array.isArray(data) ? data : null
      } catch {
        this.tree = null
      } finally {
        this.loading = false
      }
      return this.tree
    }
  }
})
