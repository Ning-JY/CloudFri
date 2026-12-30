<script setup>
// 人员详情页：基本信息 + 部门 + 账号角色 + 证件档案（证件管理自成员名单迁入此处）。
import { ref, computed, onMounted } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { useMessage } from 'naive-ui'
import api, { errMsg } from '../api'
import { avatarFor } from '../utils'
import { useAuthStore } from '../stores/auth'
import MemberFormModal from '../components/MemberFormModal.vue'
import MemberCerts from '../components/MemberCerts.vue'

const route = useRoute()
const router = useRouter()
const message = useMessage()
const auth = useAuthStore()
const memberId = Number(route.params.id)
const detail = ref(null)
const departments = ref([])
const showEdit = ref(false)

async function load() {
  try {
    const { data } = await api.get('/members/' + memberId)
    detail.value = data
  } catch (e) {
    message.error(errMsg(e) || '人员不存在')
    router.push('/members')
  }
}
onMounted(async () => {
  await load()
  const dp = await api.get('/departments?includeInactive=true')
  departments.value = dp.data
  if (route.hash === '#certs') {
    setTimeout(() => document.getElementById('certs')?.scrollIntoView({ behavior: 'smooth' }), 150)
  }
})

const deptLabel = (d) => (d.parentName ? d.parentName + ' / ' : '') + d.name
const account = computed(() => detail.value?.account || null)
async function toggleActive() {
  const { data } = await api.post(`/members/${memberId}/toggle-active`)
  message.success(data.isActive ? '已启用' : '已停用')
  load()
}
</script>

<template>
  <div v-if="detail">
    <div class="card d-head">
      <div style="display:flex;align-items:center;gap:16px;flex-wrap:wrap">
        <button class="back-ic" @click="router.push('/members')" title="返回成员名单">
          <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round"><line x1="19" y1="12" x2="5" y2="12"/><polyline points="12 19 5 12 12 5"/></svg>
        </button>
        <img :src="avatarFor(detail)" style="width:64px;height:64px;border-radius:50%;object-fit:cover;border:2px solid var(--line-soft)" />
        <div style="flex:1;min-width:200px">
          <div style="display:flex;align-items:center;gap:8px;flex-wrap:wrap">
            <span class="d-title">{{ detail.name }}</span>
            <n-tag v-if="detail.title" size="small" type="info" :bordered="false">{{ detail.title }}</n-tag>
            <n-tag size="small" :type="detail.isActive ? 'success' : 'default'" :bordered="false">{{ detail.isActive ? '在职' : '已停用' }}</n-tag>
          </div>
          <div class="small mut" style="margin-top:6px">
            {{ detail.gender === 'F' ? '女' : '男' }}
            <span v-if="detail.phone"> · {{ detail.phone }}</span>
            <span v-if="detail.department"> · {{ detail.department }}</span>
          </div>
        </div>
        <div v-if="auth.hasPerm('member:manage')" style="display:flex;gap:8px">
          <n-button size="small" @click="showEdit = true">编辑资料</n-button>
          <n-button size="small" :type="detail.isActive ? 'warning' : 'success'" ghost @click="toggleActive">{{ detail.isActive ? '停用' : '启用' }}</n-button>
        </div>
      </div>
    </div>

    <div style="display:grid;grid-template-columns:repeat(auto-fit,minmax(340px,1fr));gap:16px">
      <div class="card">
        <div class="card-h"><h3>基本信息</h3></div>
        <div class="kv-grid">
          <div class="kv"><span>姓名</span><b>{{ detail.name }}</b></div>
          <div class="kv"><span>职务</span><b>{{ detail.title || '—' }}</b></div>
          <div class="kv"><span>性别</span><b>{{ detail.gender === 'F' ? '女' : '男' }}</b></div>
          <div class="kv"><span>联系电话</span><b class="num">{{ detail.phone || '—' }}</b></div>
          <div class="kv"><span>状态</span><b>{{ detail.isActive ? '在职' : '已停用' }}</b></div>
          <div class="kv"><span>加入时间</span><b class="num">{{ (detail.createdAt || '').slice(0, 10) || '—' }}</b></div>
        </div>
        <div style="margin-top:12px">
          <div class="small faint" style="margin-bottom:6px">所属部门</div>
          <div v-if="detail.departments && detail.departments.length" style="display:flex;flex-wrap:wrap;gap:6px">
            <n-tag v-for="d in detail.departments" :key="d.id" size="small" :bordered="false" :type="d.isPrimary ? 'success' : 'default'">
              {{ deptLabel(d) }}{{ d.isPrimary ? ' · 主部门' : '' }}{{ d.isActive ? '' : '（已停用）' }}
            </n-tag>
          </div>
          <span v-else class="faint small">未挂部门</span>
        </div>
        <div v-if="detail.remark" style="margin-top:12px">
          <div class="small faint" style="margin-bottom:4px">备注</div>
          <div class="small" style="white-space:pre-wrap">{{ detail.remark }}</div>
        </div>
      </div>

      <div class="card">
        <div class="card-h"><h3>账号与角色</h3></div>
        <template v-if="account">
          <div class="kv-grid">
            <div class="kv"><span>登录账号</span><b>{{ account.userName }}</b></div>
            <div class="kv"><span>显示名</span><b>{{ account.displayName }}</b></div>
            <div class="kv"><span>账号状态</span><b>{{ account.isActive ? '启用' : '已停用' }}</b></div>
            <div class="kv"><span>最后登录</span><b class="num">{{ account.lastLoginAt ? String(account.lastLoginAt).replace('T', ' ').slice(0, 16) : '从未登录' }}</b></div>
          </div>
          <div style="margin-top:12px">
            <div class="small faint" style="margin-bottom:6px">角色</div>
            <div v-if="account.roles && account.roles.length" style="display:flex;flex-wrap:wrap;gap:6px">
              <n-tag v-for="r in account.roles" :key="r" size="small" :bordered="false" :type="r === '超级管理员' ? 'success' : 'info'">{{ r }}</n-tag>
            </div>
            <span v-else class="faint small">未分配角色</span>
          </div>
        </template>
        <div v-else class="faint small">未关联登录账号（在基础设置-账号管理中创建并关联成员）</div>
      </div>
    </div>

    <div class="card" id="certs">
      <div class="card-h"><h3>证件档案</h3></div>
      <MemberCerts :member-id="memberId" />
    </div>

    <MemberFormModal v-model:show="showEdit" :member="detail" :departments="departments" @saved="load" />
  </div>
</template>

<style scoped>
.kv-grid { display: grid; grid-template-columns: 1fr 1fr; gap: 10px 18px; }
.kv { display: flex; flex-direction: column; gap: 2px; }
.kv span { font-size: 12px; color: var(--faint); }
.kv b { font-size: 13.5px; font-weight: 600; }
</style>
