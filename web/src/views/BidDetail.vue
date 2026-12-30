<script setup>
import { ref, computed, onMounted, h } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { NTag, useMessage, useDialog } from 'naive-ui'
import api, { errMsg } from '../api'
import { fmt, fmtSize, iconBtn } from '../utils'
import { useDicts } from '../stores/dicts'
import DropZone from '../components/DropZone.vue'
import UploadBtn from '../components/UploadBtn.vue'
import PreviewModal from '../components/PreviewModal.vue'

const route = useRoute()
const router = useRouter()
const message = useMessage()
const dialog = useDialog()
const dicts = useDicts()
const id = route.params.id
const bid = ref(null)
const members = ref([])
const previewRef = ref(null)
const STATUSES = ['报名中', '编制中', '已递交', '已开标', '已中标', '未中标', '流标废标']
const CATEGORIES = ['招标文件', '商务部分', '技术部分', '中标通知书']

async function load() {
  const { data } = await api.get('/bids/' + id)
  bid.value = data
}
onMounted(async () => {
  load()
  const { data } = await api.get('/members')
  members.value = (Array.isArray(data) ? data : data.rows || []).filter(m => m.isActive !== false)
})

function filesOf(cat) { return (bid.value?.files || []).filter(f => f.category === cat) }

// 编辑
const showEdit = ref(false)
const ef = ref({})
function openEdit() {
  const b = bid.value
  ef.value = { name: b.name, client: b.client, agency: b.agency || '', deadline: b.deadline, openDate: b.openDate,
    limitAmount: b.limitAmount, deposit: b.deposit, winAmount: b.winAmount, status: b.status,
    ownerMemberId: b.ownerMemberId, note: b.note || '' }
  showEdit.value = true
}
async function saveEdit() {
  if (!ef.value.name || !ef.value.client) { message.warning('项目名称和招标人必填'); return }
  try {
    await api.put('/bids/' + id, { ...ef.value, agency: ef.value.agency || null, note: ef.value.note || null })
    message.success('已保存')
    showEdit.value = false
    load()
  } catch (e) { message.error(errMsg(e)) }
}
function del() {
  dialog.warning({
    title: '删除投标记录', content: '删除后投标文件一并删除，确定？',
    positiveText: '删除', negativeText: '取消',
    onPositiveClick: async () => {
      try { await api.delete('/bids/' + id); message.success('已删除'); router.push('/bids') }
      catch (e) { message.error(errMsg(e)) }
    }
  })
}

// 文件
async function uploadFile(cat, file, prog) {
  const fd = new FormData()
  fd.append('category', cat)
  fd.append('file', file)
  await api.post(`/bids/${id}/files`, fd, { onUploadProgress: e => prog && prog(e) })
}
function delFile(f) {
  dialog.warning({
    title: '删除文件', content: `删除「${f.fileName}」？`,
    positiveText: '删除', negativeText: '取消',
    onPositiveClick: async () => {
      try { await api.delete(`/bids/${id}/files/${f.id}`); load() }
      catch (e) { message.error(errMsg(e)) }
    }
  })
}
const FILE_COLUMNS = [
  { title: '文件名', key: 'fileName', render: (r) => h('span', { style: 'cursor:pointer;color:var(--primary,#186140)', onClick: () => previewRef.value?.open(`/bids/${id}/files/${r.id}/download`, r.fileName) }, r.fileName) },
  { title: '大小', key: 'sizeBytes', width: 100, render: (r) => fmtSize(r.sizeBytes) },
  { title: '上传人', key: 'uploadedBy', width: 100, render: (r) => r.uploadedBy || '—' },
  { title: '上传时间', key: 'uploadedAt', width: 150, render: (r) => (r.uploadedAt || '').replace('T', ' ').slice(0, 16) },
  { title: '', key: 'act', width: 90, render: (r) => h('div', { style: 'display:flex' }, [
      iconBtn('eye', 'blue', '预览', () => previewRef.value?.open(`/bids/${id}/files/${r.id}/download`, r.fileName)),
      iconBtn('trash', 'red', '删除', () => delFile(r))
    ]) }
]

// 一键生成项目
const showGen = ref(false)
const gen = ref({ bizType: '结算审核', professionalType: null })
async function generate() {
  try {
    const { data } = await api.post(`/bids/${id}/generate-project`, gen.value)
    message.success('项目已生成：' + data.code)
    showGen.value = false
    router.push('/projects/' + data.projectId)
  } catch (e) { message.error(errMsg(e)) }
}
</script>

<template>
  <div v-if="bid">
    <div class="card" style="padding:16px 18px">
      <div style="display:flex;align-items:center;gap:12px;flex-wrap:wrap">
        <n-button quaternary @click="router.push('/bids')">← 投标台账</n-button>
        <h2 style="margin:0;font-size:19px">{{ bid.name }}</h2>
        <n-tag size="small" :type="bid.status === '已中标' ? 'success' : bid.status === '未中标' || bid.status === '流标废标' ? 'error' : 'warning'" :bordered="false">{{ bid.status }}</n-tag>
        <span style="flex:1"></span>
        <n-button v-if="bid.status === '已中标' && !bid.projectId" type="primary" @click="showGen = true">一键生成项目</n-button>
        <n-button v-if="bid.projectId" type="primary" ghost @click="router.push('/projects/' + bid.projectId)">查看项目{{ bid.projectCode ? '（' + bid.projectCode + '）' : '' }}</n-button>
        <n-button @click="openEdit">编辑</n-button>
        <n-button type="error" ghost @click="del">删除</n-button>
      </div>
      <n-descriptions :column="3" label-placement="left" style="margin-top:14px">
        <n-descriptions-item label="招标人">{{ bid.client }}</n-descriptions-item>
        <n-descriptions-item label="招标代理">{{ bid.agency || '—' }}</n-descriptions-item>
        <n-descriptions-item label="负责人">{{ bid.ownerName || '—' }}</n-descriptions-item>
        <n-descriptions-item label="投标截止">{{ bid.deadline ? bid.deadline.replace('T', ' ').slice(0, 16) : '—' }}</n-descriptions-item>
        <n-descriptions-item label="开标时间">{{ bid.openDate ? bid.openDate.replace('T', ' ').slice(0, 16) : '—' }}</n-descriptions-item>
        <n-descriptions-item label="招标限价">{{ fmt(bid.limitAmount) }} 元</n-descriptions-item>
        <n-descriptions-item label="投标保证金">{{ fmt(bid.deposit) }} 元</n-descriptions-item>
        <n-descriptions-item label="中标金额">{{ fmt(bid.winAmount) }} 元</n-descriptions-item>
        <n-descriptions-item label="备注">{{ bid.note || '—' }}</n-descriptions-item>
      </n-descriptions>
    </div>

    <div v-for="cat in CATEGORIES" :key="cat" class="card" style="padding:14px 18px">
      <div style="display:flex;align-items:center;gap:10px;margin-bottom:10px">
        <h3 style="margin:0;font-size:16px">{{ cat }}</h3>
        <span class="small faint">{{ filesOf(cat).length }} 个文件</span>
        <span style="flex:1"></span>
        <UploadBtn label="上传" :upload="(file, prog) => uploadFile(cat, file, prog)" @done="load" />
      </div>
      <DropZone multiple :hint="'松开上传到' + cat" :upload="(file, prog) => uploadFile(cat, file, prog)" @done="load">
        <n-data-table v-if="filesOf(cat).length" :columns="FILE_COLUMNS" :data="filesOf(cat)" :bordered="false" :pagination="false" />
        <div v-else class="small faint" style="padding:14px 0;text-align:center">暂无文件，可拖拽到这里上传</div>
      </DropZone>
    </div>

    <n-modal :mask-closable="false" v-model:show="showEdit" preset="card" title="编辑投标" style="width:640px;max-width:94vw">
      <n-form label-placement="left" label-width="96">
        <n-form-item label="项目名称"><n-input v-model:value="ef.name" /></n-form-item>
        <n-form-item label="招标人"><n-input v-model:value="ef.client" /></n-form-item>
        <n-form-item label="招标代理"><n-input v-model:value="ef.agency" /></n-form-item>
        <div style="display:grid;grid-template-columns:1fr 1fr;gap:12px">
          <n-form-item label="投标截止"><n-date-picker v-model:formatted-value="ef.deadline" type="datetime" value-format="yyyy-MM-dd HH:mm:ss" clearable style="width:100%" /></n-form-item>
          <n-form-item label="开标时间"><n-date-picker v-model:formatted-value="ef.openDate" type="datetime" value-format="yyyy-MM-dd HH:mm:ss" clearable style="width:100%" /></n-form-item>
          <n-form-item label="招标限价"><n-input-number v-model:value="ef.limitAmount" :precision="2" :show-button="false" placeholder="元" style="width:100%" /></n-form-item>
          <n-form-item label="投标保证金"><n-input-number v-model:value="ef.deposit" :precision="2" :show-button="false" placeholder="元" style="width:100%" /></n-form-item>
          <n-form-item label="中标金额"><n-input-number v-model:value="ef.winAmount" :precision="2" :show-button="false" placeholder="元，中标后填" style="width:100%" /></n-form-item>
          <n-form-item label="状态"><n-select v-model:value="ef.status" :options="STATUSES.map(s => ({ label: s, value: s }))" /></n-form-item>
          <n-form-item label="负责人"><n-select v-model:value="ef.ownerMemberId" :options="members.map(m => ({ label: m.name, value: m.id }))" clearable /></n-form-item>
        </div>
        <n-form-item label="备注"><n-input v-model:value="ef.note" type="textarea" :rows="2" /></n-form-item>
      </n-form>
      <template #footer>
        <div style="display:flex;justify-content:flex-end;gap:10px">
          <n-button @click="showEdit = false">取消</n-button>
          <n-button type="primary" @click="saveEdit">保存</n-button>
        </div>
      </template>
    </n-modal>

    <n-modal :mask-closable="false" v-model:show="showGen" preset="card" title="一键生成项目" style="width:480px;max-width:94vw">
      <p class="small" style="margin-top:0">按投标信息预填：项目名称、招标人（甲方）、中标金额（{{ fmt(bid.winAmount) }} 元，作咨询费）带入新项目，状态「编制中」。投标文件不自动搬过去。</p>
      <n-form label-placement="left" label-width="96">
        <n-form-item label="业务类型"><n-select v-model:value="gen.bizType" :options="dicts.names('BizType').map(s => ({ label: s, value: s }))" /></n-form-item>
        <n-form-item label="专业类型"><n-select v-model:value="gen.professionalType" :options="dicts.names('ProfessionalType').map(s => ({ label: s, value: s }))" clearable placeholder="选填" /></n-form-item>
      </n-form>
      <template #footer>
        <div style="display:flex;justify-content:flex-end;gap:10px">
          <n-button @click="showGen = false">取消</n-button>
          <n-button type="primary" @click="generate">生成项目</n-button>
        </div>
      </template>
    </n-modal>

    <PreviewModal ref="previewRef" />
  </div>
</template>
