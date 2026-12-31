<script setup>
import { ref, computed, onMounted, watch, h } from 'vue'
import { NButton, NTag, useMessage, useDialog } from 'naive-ui'
import api, { errMsg } from '../api'
import { iconBtn } from '../utils'
import { useAuthStore } from '../stores/auth'
import Pager from '../components/Pager.vue'
import FormDesignPaper from '../components/FormDesignPaper.vue'
import FormDesigner from '../components/FormDesigner.vue'
import { parseDesign, designHtml } from '../components/formDesign'
import { applyCalc, formatFieldValue, numOf } from '../components/formCalc'
import { usePager } from '../composables/usePager'

const message = useMessage()
const dialog = useDialog()
const auth = useAuthStore()
const canManageTpl = computed(() => auth.hasPerm('form:template'))

const templates = ref([])
const records = ref([])
const activeTpl = ref(0)
const searchQ = ref('')
const searchBy = ref('')
const dateRange = ref(null)

const schemaOf = (t) => { try { return JSON.parse(t?.schemaJson || '{}') } catch { return { fields: [], opinions: [] } } }
const fieldsOf = (t) => { try { return JSON.parse(t?.fieldsJson || '[]') } catch { return [] } }
const tplById = (id) => templates.value.find(t => t.id === id)
const esc = (s) => String(s ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]))

// 计算字段实时求和/大写（填写时）；明细字段（名称以数字结尾）按行分组折叠，财务表几十个字段不刷屏
const groupedFields = computed(() => {
  const fs = fieldsOf(curTpl.value)
  const groups = []
  for (const f of fs) {
    const m = f.name.match(/^(.*?)(\d+)$/)
    if (m) {
      const title = '明细行 ' + m[2]
      const last = groups[groups.length - 1]
      if (last?.title === title) { last.fields.push(f); continue }
      groups.push({ title, fields: [f] })
    } else groups.push({ title: null, fields: [f] })
  }
  return groups
})
const fieldByName = computed(() => Object.fromEntries(fieldsOf(curTpl.value).map(f => [f.name, f])))

const pager = usePager()
const total = ref(0)
async function load(resetPage = true) {
  if (resetPage !== false) pager.reset()
  const params = { templateId: activeTpl.value || undefined, q: searchQ.value || undefined,
    filledBy: searchBy.value || undefined, page: pager.page.value, pageSize: pager.pageSize.value }
  if (dateRange.value?.length === 2) {
    params.from = new Date(dateRange.value[0]).toISOString().slice(0, 10)
    params.to = new Date(dateRange.value[1]).toISOString().slice(0, 10)
  }
  const [t, r] = await Promise.all([api.get('/forms/templates'), api.get('/forms/records', { params })])
  templates.value = t.data
  records.value = r.data.rows
  total.value = r.data.total
}
onMounted(load)
watch(activeTpl, () => load())
watch([pager.page, pager.pageSize], () => load(false))

const summaryOf = (r) => {
  try {
    const d = JSON.parse(r.dataJson)
    return d.reason || d['用印事由'] || Object.values(d).find(v => v) || '—'
  } catch { return '—' }
}

// ---------- 填写 / 编辑 / 查看 ----------
const showForm = ref(false)
const mode = ref('fill') // fill | view
const curTpl = ref(null) // 模板或记录快照拼的伪模板
const curRecord = ref(null)
const formData = ref({})
let fillCtx = null
watch(formData, () => {
  if (curTpl.value && ['docx','design','xlsx'].includes(curTpl.value.kind))
    applyCalc(fieldsOf(curTpl.value), formData.value)
}, { deep: true })

async function ensureCtx() {
  if (!fillCtx) { try { fillCtx = (await api.get('/forms/fill-context')).data } catch { fillCtx = {} } }
  return fillCtx
}

async function openFill(t, record = null, prefill = null) {
  curTpl.value = t
  curRecord.value = record
  if (record) formData.value = JSON.parse(record.dataJson)
  else if (prefill) formData.value = { ...prefill }
  else {
    formData.value = {}
    if (['docx','design','xlsx'].includes(t.kind)) {
      const ctx = await ensureCtx()
      for (const f of fieldsOf(t)) {
        if (f.auto === 'user') formData.value[f.name] = ctx.userName || ''
        else if (f.auto === 'department') formData.value[f.name] = ctx.department || ''
        else if (f.auto === 'today') formData.value[f.name] = ctx.today || ''
        else if (f.default) formData.value[f.name] = f.default
      }
    }
  }
  mode.value = 'fill'
  showForm.value = true
}

// 记录详情（带快照）拼伪模板，旧记录按填写时版式
async function recordTpl(r) {
  const { data } = await api.get('/forms/records/' + r.id)
  const t = tplById(data.templateId) || {}
  return {
    detail: data,
    tpl: { ...t, id: data.templateId, name: data.templateName, kind: data.templateKind,
      schemaJson: data.schemaJson, fieldsJson: data.fieldsJson, previewHtml: data.previewHtml, designJson: data.designJson }
  }
}
async function openView(r) {
  const { detail, tpl } = await recordTpl(r)
  curTpl.value = tpl
  curRecord.value = detail
  formData.value = JSON.parse(detail.dataJson)
  mode.value = 'view'
  showForm.value = true
}
async function openEdit(r) {
  const { detail, tpl } = await recordTpl(r)
  openFill(tpl, detail)
}
async function copyOf(r) {
  const { detail, tpl } = await recordTpl(r)
  // 复制新建用当前模板版（停用则用快照版式仍可填新记录由后端拦截停用）
  openFill(tplById(r.templateId) || tpl, null, JSON.parse(detail.dataJson))
}

function validate() {
  if (!['docx','design','xlsx'].includes(curTpl.value?.kind)) return true
  for (const f of fieldsOf(curTpl.value)) {
    if (f.type !== 'calc' && f.required && !String(formData.value[f.name] ?? '').trim()) {
      message.warning(`请填写「${f.name}」`)
      return false
    }
  }
  return true
}
async function save(status = '已保存') {
  if (status !== '草稿' && !validate()) return
  try {
    if (curRecord.value) {
      await api.put('/forms/records/' + curRecord.value.id, { data: formData.value, status })
      message.success(status === '草稿' ? '草稿已保存' : '已保存修改')
    } else {
      const { data } = await api.post('/forms/records', { templateId: curTpl.value.id, data: formData.value, status })
      message.success((status === '草稿' ? '草稿已保存 ' : '已保存 ') + data.no)
    }
    showForm.value = false
    load()
  } catch (e) { message.error(errMsg(e)) }
}
function del(r) {
  dialog.warning({ title: '删除记录', content: `确定删除记录 ${r.no}？`, positiveText: '删除', negativeText: '取消',
    onPositiveClick: async () => { await api.delete('/forms/records/' + r.id); message.success('已删除'); load() } })
}

// docx 预览：占位符 span 替换为填写值（空值显示灰色字段名）
const fillPreview = (html, data) => (html || '')
  .replace(/<span class="ff" data-f="([^"]*)"(?:\s+style="([^"]*)")?>\{\{[^}]*\}\}<\/span>/g, (m, name, style) => {
    const v = formatFieldValue(fieldByName.value[name], data[name])
    const st = style ? ` style="${style}"` : ''
    return v.trim() !== ''
      ? `<span class="ffv"${st}>${esc(v).replace(/\n/g, '<br>')}</span>`
      : `<span class="ffe"${st}>${esc(name)}</span>`
  })
  // Excel 公式 SUM 区域小计：随明细填写实时求和
  .replace(/<span class="ffsum" data-fields="([^"]*)">[^<]*<\/span>/g, (m, names) => {
    const sum = names.split(',').reduce((a, n) => a + numOf(data, n), 0)
    return `<span class="ffv">${sum.toLocaleString('zh-CN', { minimumFractionDigits: 2, maximumFractionDigits: 2 })}</span>`
  })
const previewHtml = computed(() => fillPreview(curTpl.value?.previewHtml, formData.value))
const isLandscape = computed(() => (curTpl.value?.previewHtml || '').includes('data-orient="landscape"')
  || (curTpl.value?.kind === 'design' && curDesign.value?.orientation === 'landscape'))

function formalHTML(t, data) {
  const sc = schemaOf(t)
  let rows = ''
  let i = 0
  const fs = sc.fields || []
  while (i < fs.length) {
    const f = fs[i]
    if (f.w === 2 || i + 1 >= fs.length || fs[i + 1].w === 2) {
      rows += `<tr><td class="lb">${esc(f.lb)}</td><td colspan="3">${esc(data[f.k] ?? '')}</td></tr>`; i += 1
    } else {
      const g = fs[i + 1]
      rows += `<tr><td class="lb">${esc(f.lb)}</td><td>${esc(data[f.k] ?? '')}</td><td class="lb">${esc(g.lb)}</td><td>${esc(data[g.k] ?? '')}</td></tr>`; i += 2
    }
  }
  rows += (sc.opinions || []).map(o => `<tr><td class="lb">${esc(o)}</td><td colspan="3" class="opinion"><div class="signline">签字：　　　　　　日期：　　　　　</div></td></tr>`).join('')
  return `<h2>宜宾规划设计咨询集团有限公司</h2><h4>${esc(t.name)}</h4><table class="ftab">${rows}</table>`
}
const curDesign = computed(() => curTpl.value?.kind === 'design' ? parseDesign(curTpl.value.designJson) : null)
const paperHtml = computed(() => ['docx','xlsx'].includes(curTpl.value?.kind)
  ? previewHtml.value
  : curTpl.value?.kind === 'design'
    ? designHtml(curDesign.value, formData.value, { forPrint: true })
    : (curTpl.value ? formalHTML(curTpl.value, formData.value) : ''))

const PRINT_CSS = `@page{size:A4;margin:18mm 16mm}body{font-family:"Microsoft YaHei","PingFang SC",sans-serif;color:#222;font-size:14px;line-height:1.7}
h2{text-align:center;font-size:20px;margin:0 0 4px}h4{text-align:center;font-size:16px;margin:0 0 16px}p{margin:4px 0}
table.dtab,.ftab{width:100%;border-collapse:collapse;font-size:14px;table-layout:fixed}
table.dtab td,.ftab td{border:1px solid #666;padding:9px 12px;vertical-align:top;line-height:1.7;word-break:break-all}
.ftab td.lb{width:120px;background:#f2f2f2;font-weight:600}.signline{margin-top:44px;text-align:right;color:#999;font-size:12px}
.ffe{color:#bbb}.ffv{color:#222}
.dpage{color:#000}.dpage p{margin:0}.dpage table.dtab{border-collapse:collapse;table-layout:fixed}
.dpage table.dtab td{word-break:break-all;overflow-wrap:anywhere;overflow:visible;white-space:normal;-webkit-print-color-adjust:exact;print-color-adjust:exact}`

function printHtml(title, html) {
  const w = window.open('', '_blank')
  if (!w) { message.warning('浏览器拦截了打印窗口'); return }
  const landscape = html.includes('data-orient="landscape"')
  const css = html.includes('class="dpage"')
    ? PRINT_CSS.replace('@page{size:A4;margin:18mm 16mm}',
        `@page{size:A4 ${landscape ? 'landscape' : 'portrait'};margin:0}body{margin:0}`)
    : landscape // 在线设计横向表
      ? PRINT_CSS.replace('@page{size:A4;margin:18mm 16mm}', '@page{size:A4 landscape;margin:12mm}')
      : PRINT_CSS
  w.document.write(`<html><head><meta charset="utf-8"><title>${esc(title)}</title><style>${css}</style></head><body>${html}</body></html>`)
  w.document.close(); w.focus(); w.print()
}
async function printRecord(r) {
  const { detail, tpl } = await recordTpl(r)
  const data = JSON.parse(detail.dataJson)
  if (tpl.kind === 'design') {
    printHtml(tpl.name, designHtml(parseDesign(tpl.designJson), data, { forPrint: true }))
  } else if (tpl.kind === 'docx' || tpl.kind === 'xlsx') {
    printHtml(tpl.name, fillPreview(tpl.previewHtml, data))
  } else printHtml(tpl.name, formalHTML(tpl, data))
}

async function downloadWord(r) {
  if (['docx','design','xlsx'].includes(r.templateKind)) {
    try {
      const { data } = await api.get(`/forms/records/${r.id}/download`, { responseType: 'blob' })
      const a = document.createElement('a')
      a.href = URL.createObjectURL(data)
      a.download = `${r.no}-${r.templateName}.${r.templateKind === 'xlsx' ? 'xlsx' : 'docx'}`
      a.click()
      setTimeout(() => URL.revokeObjectURL(a.href), 600)
    } catch (e) { message.error(errMsg(e)) }
    return
  }
  const t = tplById(r.templateId)
  const html = `<html xmlns:o="urn:schemas-microsoft-com:office:office" xmlns:w="urn:schemas-microsoft-com:office:word"><head><meta charset="utf-8"><title>${esc(t.name)}</title><style>table{border-collapse:collapse;width:100%}td{border:1px solid #888;padding:8px 12px}h2,h4{text-align:center}</style></head><body>${formalHTML(t, JSON.parse(r.dataJson))}</body></html>`
  const blob = new Blob(['\ufeff' + html], { type: 'application/msword' })
  const a = document.createElement('a')
  a.href = URL.createObjectURL(blob)
  a.download = `${r.no}-${t.name}.doc`
  a.click()
  setTimeout(() => URL.revokeObjectURL(a.href), 600)
}

const columns = [
  { title: '编号', key: 'no', width: 130, render: (r) => h('span', { class: 'num faint' }, r.no) },
  { title: '模板', key: 'templateName', width: 120 },
  { title: '摘要', key: 'summary', ellipsis: { tooltip: true }, render: (r) => summaryOf(r) },
  { title: '状态', key: 'status', width: 76, render: (r) => h(NTag, { size: 'small', type: r.status === '草稿' ? 'warning' : 'success', bordered: false }, () => r.status || '已保存') },
  { title: '填写人', key: 'filledByName', width: 90, render: (r) => r.filledByName || '—' },
  { title: '填写日期', key: 'createdAt', width: 110, render: (r) => String(r.createdAt).slice(0, 10) },
  { title: '操作', key: 'act', width: 216, render: (r) => h('div', { style: 'display:flex' }, [
    iconBtn('eye', 'blue', '查看', () => openView(r)),
    auth.hasPerm('form:edit') ? iconBtn('pencil', 'green', '编辑', () => openEdit(r)) : null,
    auth.hasPerm('form:create') ? iconBtn('copy', 'orange', '复制新建', () => copyOf(r)) : null,
    iconBtn('download', 'slate', r.templateKind === 'xlsx' ? '下载 Excel' : '下载 Word', () => downloadWord(r)),
    iconBtn('printer', 'violet', '打印', () => printRecord(r)),
    auth.hasPerm('form:delete') ? iconBtn('trash', 'red', '删除', () => del(r)) : null
  ].filter(Boolean)) }
]

// ---------- 模板管理（form:template） ----------
const showTplMgr = ref(false)
const allTemplates = ref([])
const tplForm = ref({ name: '', code: '', desc: '' })
const uploadFile = ref(null)
const reuploadFor = ref(null) // 正在改版的模板
const editingTpl = ref(null)
const editFields = ref([])

async function loadAllTemplates() {
  const { data } = await api.get('/forms/templates/all')
  allTemplates.value = data
}
async function openTplMgr() { showTplMgr.value = true; await loadAllTemplates() }

function pickFile(e, target) {
  const f = e.target.files?.[0]
  if (!f) return
  if (/\.doc$/i.test(f.name) && !/\.docx$/i.test(f.name)) {
    message.warning('不支持 .doc 旧格式，请在 Word 中另存为 .docx 后再上传')
    e.target.value = ''
    return
  }
  if (/\.xls$/i.test(f.name) && !/\.xlsx$/i.test(f.name)) {
    message.warning('不支持 .xls 旧格式，请在 Excel 中另存为 .xlsx 后再上传')
    e.target.value = ''
    return
  }
  if (target === 'new') uploadFile.value = f
  else doReupload(target, f)
  e.target.value = ''
}
async function doUploadNew() {
  if (!tplForm.value.name.trim()) { message.warning('请填写模板名称'); return }
  if (!uploadFile.value) { message.warning('请选择 .docx / .xlsx 模板文件'); return }
  const fd = new FormData()
  fd.append('name', tplForm.value.name)
  fd.append('code', tplForm.value.code || '')
  fd.append('desc', tplForm.value.desc || '')
  fd.append('file', uploadFile.value)
  try {
    const { data } = await api.post('/forms/templates/upload', fd)
    message.success('模板已创建，可在下方配置字段' + (data.note ? '；' + data.note : ''))
    tplForm.value = { name: '', code: '', desc: '' }
    uploadFile.value = null
    await loadAllTemplates(); load()
  } catch (e) { message.error(errMsg(e)) }
}
async function doReupload(t, f) {
  const fd = new FormData()
  fd.append('templateId', t.id)
  fd.append('file', f)
  try {
    const { data } = await api.post('/forms/templates/upload', fd)
    message.success(`「${t.name}」已发布新版本，旧记录版式不变` + (data.note ? '；' + data.note : ''))
    await loadAllTemplates(); load()
  } catch (e) { message.error(errMsg(e)) }
}
function startEditTpl(t) {
  editingTpl.value = { ...t }
  editFields.value = fieldsOf(t).map(f => ({ ...f, optionsText: (f.options || []).join('、'),
    calcKind: f.calc?.kind || 'sum', calcFields: f.calc?.fields || [], calcField: f.calc?.field || null }))
}
async function saveTplEdit() {
  const t = editingTpl.value
  const fields = editFields.value.map(f => ({
    name: f.name, type: f.type, required: f.type === 'calc' ? false : !!f.required,
    options: f.type === 'select' ? f.optionsText.split(/[、,，]/).map(s => s.trim()).filter(Boolean) : null,
    default: f.type === 'calc' ? null : (f.default || null), auto: f.type === 'calc' ? null : (f.auto || null),
    calc: f.type === 'calc'
      ? (f.calcKind === 'upper' ? { kind: 'upper', field: f.calcField } : { kind: 'sum', fields: f.calcFields })
      : null
  }))
  try {
    await api.put('/forms/templates/' + t.id, { name: t.name, code: t.code, desc: t.desc, sort: t.sort, fields })
    message.success('模板配置已保存')
    editingTpl.value = null
    await loadAllTemplates(); load()
  } catch (e) { message.error(errMsg(e)) }
}
async function toggleTpl(t) {
  await api.post(`/forms/templates/${t.id}/active`, { active: !t.isActive })
  message.success(t.isActive ? '已停用' : '已启用')
  await loadAllTemplates(); load()
}
async function copyTpl(t) {
  await api.post(`/forms/templates/${t.id}/copy`)
  message.success('已复制')
  await loadAllTemplates(); load()
}
const showDesigner = ref(false)
const designerTpl = ref(null)
function openDesigner(t = null) { designerTpl.value = t; showDesigner.value = true }
async function onDesignerSaved() { await loadAllTemplates(); load() }
async function copyAsDesign(t) {
  try {
    await api.post(`/forms/templates/${t.id}/copy-as-design`)
    message.success('已复制为在线设计版，可点「设计」调整版式')
    await loadAllTemplates(); load()
  } catch (e) { message.error(errMsg(e)) }
}
const kindTag = (t) => t.kind === 'docx' ? 'Word上传 v' + t.version
  : t.kind === 'xlsx' ? 'Excel上传 v' + t.version
  : t.kind === 'design' ? '在线设计 v' + t.version : '内置'
const kindTagType = (t) => t.kind === 'design' ? 'success' : t.kind === 'xlsx' ? 'warning' : t.kind === 'docx' ? 'info' : 'default'
const TYPE_OPTS = [
  { label: '文本', value: 'text' }, { label: '多行文本', value: 'textarea' },
  { label: '日期', value: 'date' }, { label: '数字', value: 'number' }, { label: '下拉选项', value: 'select' },
  { label: '计算（自动）', value: 'calc' }
]
const CALC_OPTS = [
  { label: '求和', value: 'sum' }, { label: '金额大写', value: 'upper' }
]
const AUTO_OPTS = [
  { label: '不自动带入', value: null }, { label: '当前用户姓名', value: 'user' },
  { label: '所属部门', value: 'department' }, { label: '今天日期', value: 'today' }
]
</script>

<template>
  <div>
    <div class="card">
      <div class="card-h"><h3>选择模板</h3><div class="sp"></div>
        <span class="small faint">点击模板开始填写，保存后进入下方记录</span>
        <n-button v-if="canManageTpl" size="small" style="margin-left:12px" @click="openTplMgr">模板管理</n-button>
      </div>
      <div class="tpl-grid">
        <button v-for="t in templates" :key="t.id" class="tpl-card" @click="openFill(t)">
          <b>{{ t.name }}
            <n-tag size="tiny" :type="kindTagType(t)" :bordered="false" style="margin-left:6px">{{ kindTag(t) }}</n-tag>
          </b>
          <p>{{ t.desc }}</p>
          <n-button size="small" type="primary" @click.stop="openFill(t)">开始填写</n-button>
        </button>
      </div>
    </div>

    <div class="card">
      <div class="card-h"><h3>填写记录</h3><div class="sp"></div>
        <n-input v-model:value="searchQ" placeholder="关键词（编号/内容）" clearable style="width:170px" @keyup.enter="load()" />
        <n-input v-model:value="searchBy" placeholder="填写人" clearable style="width:110px;margin-left:8px" @keyup.enter="load()" />
        <n-date-picker v-model:value="dateRange" type="daterange" clearable style="width:250px;margin-left:8px" @update:value="load()" />
        <n-select v-model:value="activeTpl" style="width:170px;margin-left:8px" :options="[{label:'全部模板',value:0},...templates.map(t=>({label:t.name,value:t.id}))]" />
        <n-button size="small" type="primary" style="margin-left:8px" @click="load()">查询</n-button>
      </div>
      <n-data-table :columns="columns" :data="records" :bordered="false" :pagination="false" />
      <Pager v-model:page="pager.page.value" v-model:page-size="pager.pageSize.value" :total="total" />
      <div v-if="!records.length" class="faint" style="text-align:center;padding:22px">暂无填写记录</div>
    </div>

    <!-- 填写 / 查看 -->
    <n-modal :mask-closable="false" v-model:show="showForm" preset="card"
      :title="curTpl ? curTpl.name + (mode === 'view' ? ' · 查看' : curRecord ? ' · 编辑' : ' · 填写') : '表单'"
      :style="['docx','design','xlsx'].includes(curTpl?.kind) ? 'width:1280px;max-width:97vw;border-radius:16px' : 'width:680px;border-radius:16px'">
      <div v-if="['docx','design','xlsx'].includes(curTpl?.kind)" :class="mode === 'fill' ? 'fill-split' : 'view-wrap'">
        <div v-if="mode === 'fill'" class="fill-form">
          <n-form label-placement="top">
            <template v-for="(g, gi) in groupedFields" :key="gi">
              <details v-if="g.title" class="detail-group" :open="groupedFields.slice(0, gi).filter(x => x.title).length < 2">
                <summary>{{ g.title }}</summary>
                <n-form-item v-for="f in g.fields" :key="f.name" :label="f.name" :required="f.required">
                  <n-input v-if="f.type === 'calc'" :value="formData[f.name] ?? ''" readonly placeholder="自动计算" />
                  <n-select v-else-if="f.type === 'select'" v-model:value="formData[f.name]" clearable
                    :options="(f.options || []).map(o => ({ label: o, value: o }))" :placeholder="'请选择' + f.name" />
                  <n-date-picker v-else-if="f.type === 'date'" fast-year-select fast-month-select
                    v-model:formatted-value="formData[f.name]" value-format="yyyy-MM-dd" type="date" style="width:100%" />
                  <n-input v-else-if="f.type === 'textarea'" v-model:value="formData[f.name]" type="textarea"
                    :autosize="{ minRows: 2, maxRows: 6 }" :placeholder="'请填写' + f.name" />
                  <n-input v-else v-model:value="formData[f.name]" :placeholder="'请填写' + f.name" />
                </n-form-item>
              </details>
              <n-form-item v-else v-for="f in g.fields" :key="f.name" :label="f.name" :required="f.required">
                <n-input v-if="f.type === 'calc'" :value="formData[f.name] ?? ''" readonly placeholder="自动计算" />
                <n-select v-else-if="f.type === 'select'" v-model:value="formData[f.name]" clearable
                  :options="(f.options || []).map(o => ({ label: o, value: o }))" :placeholder="'请选择' + f.name" />
                <n-date-picker v-else-if="f.type === 'date'" fast-year-select fast-month-select
                  v-model:formatted-value="formData[f.name]" value-format="yyyy-MM-dd" type="date" style="width:100%" />
                <n-input v-else-if="f.type === 'textarea'" v-model:value="formData[f.name]" type="textarea"
                  :autosize="{ minRows: 2, maxRows: 6 }" :placeholder="'请填写' + f.name" />
                <n-input v-else v-model:value="formData[f.name]" :placeholder="'请填写' + f.name" />
              </n-form-item>
            </template>
          </n-form>
        </div>
        <div class="fill-preview">
          <FormDesignPaper v-if="curTpl.kind === 'design'" :design="curDesign" :data="formData" />
          <div v-else class="paper docx-paper" :class="{ landscape: isLandscape }" v-html="previewHtml"></div>
          <div class="small faint" style="margin-top:8px">{{ curTpl.kind === 'design'
            ? '在线设计版：预览即打印版式；PDF 用打印时另存为 PDF。'
            : curTpl.kind === 'xlsx'
              ? 'Excel 版预览为近似版式（横向表按横向打印），精确版式以下载的 Excel 为准；PDF 用打印时另存为 PDF。'
              : 'Word 版预览为近似版式，精确版式以下载的 Word 为准；PDF 用打印时另存为 PDF。' }}</div>
        </div>
      </div>
      <div v-else-if="mode === 'fill' && curTpl">
        <n-form label-placement="top">
          <div style="display:grid;grid-template-columns:1fr 1fr;gap:0 14px">
            <n-form-item v-for="f in schemaOf(curTpl).fields" :key="f.k" :label="f.lb" :style="f.w === 2 ? 'grid-column:1/-1' : ''">
              <n-select v-if="f.type === 'sel'" v-model:value="formData[f.k]" :options="f.opts.map(o => ({ label: o, value: o }))" />
              <n-date-picker fast-year-select fast-month-select v-else-if="f.type === 'date'" v-model:formatted-value="formData[f.k]" value-format="yyyy-MM-dd" type="date" style="width:100%" />
              <n-input v-else v-model:value="formData[f.k]" :placeholder="f.ph || ''" />
            </n-form-item>
          </div>
        </n-form>
      </div>
      <div v-else-if="curTpl" class="paper" v-html="paperHtml"></div>
      <template #footer>
        <div style="display:flex;justify-content:flex-end;gap:10px" v-if="mode === 'fill'">
          <n-button @click="showForm = false">取消</n-button>
          <n-button @click="save('草稿')">保存草稿</n-button>
          <n-button type="primary" @click="save('已保存')">保存记录</n-button>
        </div>
        <div style="display:flex;justify-content:flex-end;gap:10px" v-else>
          <n-button @click="showForm = false">关闭</n-button>
          <n-button @click="downloadWord(curRecord)">下载 {{ curTpl.kind === 'xlsx' ? 'Excel' : 'Word' }}</n-button>
          <n-button @click="printHtml(curTpl.name, paperHtml)">打印</n-button>
          <n-button v-if="auth.hasPerm('form:create')" @click="copyOf(curRecord)">复制新建</n-button>
          <n-button v-if="auth.hasPerm('form:edit')" type="primary" @click="openEdit(curRecord)">编辑</n-button>
        </div>
      </template>
    </n-modal>

    <!-- 模板管理 -->
    <n-modal :mask-closable="false" v-model:show="showTplMgr" preset="card" title="流程模板管理" style="width:980px;max-width:96vw;border-radius:16px">
      <div class="small faint" style="margin-bottom:12px">
        三种方式共存：<b>Word 上传</b>（.docx 里写 <b>&#123;&#123;字段名&#125;&#125;</b> 占位）、
        <b>Excel 上传</b>（.xlsx 单元格里写占位，多 sheet 取第一个有内容的为模板页）与
        <b>在线设计</b>（系统里设计表格版式，所见即所得）。改版都发布新版本，不用重新部署，旧记录仍按旧版式。
        字段可设「计算」类型自动求和/金额大写。.doc/.xls 请先另存为 .docx/.xlsx。
      </div>
      <div style="display:flex;gap:8px;align-items:center;flex-wrap:wrap;margin-bottom:16px">
        <n-input v-model:value="tplForm.name" placeholder="新模板名称" style="width:180px" />
        <n-input v-model:value="tplForm.code" placeholder="编号前缀（如 YY）" style="width:140px" />
        <n-input v-model:value="tplForm.desc" placeholder="说明" style="width:220px" />
        <label class="file-pick">
          {{ uploadFile ? uploadFile.name : '选择 .docx/.xlsx 文件' }}
          <input type="file" accept=".docx,.xlsx" hidden @change="pickFile($event, 'new')" />
        </label>
        <n-button type="primary" @click="doUploadNew">上传新建模板</n-button>
        <n-button type="success" @click="openDesigner()">+ 在线设计新建</n-button>
      </div>

      <n-data-table :bordered="false" :pagination="false" :data="allTemplates" :columns="[
        { title: '模板', key: 'name', render: (t) => h('span', null, [t.name, h(NTag, { size: 'tiny', type: kindTagType(t), bordered: false, style: 'margin-left:6px' }, () => kindTag(t))]) },
        { title: '编号前缀', key: 'code', width: 90 },
        { title: '状态', key: 'isActive', width: 80, render: (t) => h(NTag, { size: 'small', type: t.isActive ? 'success' : 'default', bordered: false }, () => t.isActive ? '启用' : '已停用') },
        { title: '操作', key: 'act', width: 460, render: (t) => h('div', { style: 'display:flex;gap:6px;flex-wrap:wrap' }, [
            h(NButton, { size: 'small', onClick: () => startEditTpl(t) }, () => '配置'),
            t.kind === 'design' ? h(NButton, { size: 'small', type: 'success', onClick: () => openDesigner(t) }, () => '设计') : null,
            ['docx','xlsx'].includes(t.kind) ? h(NButton, { size: 'small', onClick: () => copyAsDesign(t) }, () => '复制为在线设计') : null,
            ['docx','xlsx'].includes(t.kind) ? h('label', { class: 'file-pick small' }, ['重新上传改版', h('input', { type: 'file', accept: t.kind === 'xlsx' ? '.xlsx' : '.docx', hidden: true, onChange: (e) => pickFile(e, t) })]) : null,
            h(NButton, { size: 'small', onClick: () => copyTpl(t) }, () => '复制'),
            h(NButton, { size: 'small', onClick: () => toggleTpl(t) }, () => t.isActive ? '停用' : '启用')
          ].filter(Boolean)) }
      ]" />

      <div v-if="editingTpl" style="margin-top:18px;border-top:1px solid var(--line-soft);padding-top:14px">
        <h4 style="margin:0 0 10px">配置「{{ editingTpl.name }}」</h4>
        <div style="display:flex;gap:8px;flex-wrap:wrap;margin-bottom:12px">
          <n-input v-model:value="editingTpl.name" placeholder="模板名称" style="width:200px" />
          <n-input v-model:value="editingTpl.code" placeholder="编号前缀" style="width:120px" />
          <n-input v-model:value="editingTpl.desc" placeholder="说明" style="width:280px" />
        </div>
        <div v-if="['docx','design','xlsx'].includes(editingTpl.kind)">
          <div v-for="f in editFields" :key="f.name" class="field-cfg-row">
            <b style="width:150px">{{ f.name }}</b>
            <n-select v-model:value="f.type" :options="TYPE_OPTS" style="width:120px" />
            <template v-if="f.type === 'calc'">
              <n-select v-model:value="f.calcKind" :options="CALC_OPTS" style="width:110px" />
              <n-select v-if="f.calcKind === 'sum'" v-model:value="f.calcFields" multiple clearable
                :options="editFields.filter(x => x.name !== f.name).map(x => ({ label: x.name, value: x.name }))"
                placeholder="选择求和字段" style="width:340px" />
              <n-select v-else v-model:value="f.calcField" clearable
                :options="editFields.filter(x => x.name !== f.name).map(x => ({ label: x.name, value: x.name }))"
                placeholder="选择金额字段" style="width:200px" />
            </template>
            <template v-else>
              <n-checkbox v-model:checked="f.required">必填</n-checkbox>
              <n-input v-if="f.type === 'select'" v-model:value="f.optionsText" placeholder="选项，用、分隔" style="width:240px" />
              <n-input v-else v-model:value="f.default" placeholder="默认值（可空）" style="width:160px" />
              <n-select v-model:value="f.auto" :options="AUTO_OPTS" style="width:150px" />
            </template>
          </div>
        </div>
        <div v-else class="small faint">内置模板字段固定，只能改名称/编号/说明。</div>
        <div style="display:flex;justify-content:flex-end;gap:10px;margin-top:14px">
          <n-button @click="editingTpl = null">取消</n-button>
          <n-button type="primary" @click="saveTplEdit">保存配置</n-button>
        </div>
      </div>
    </n-modal>
    <FormDesigner v-model:show="showDesigner" :template="designerTpl" @saved="onDesignerSaved" />
  </div>
</template>

<style scoped>
.fill-split { display: grid; grid-template-columns: 320px minmax(0, 1fr); gap: 18px; align-items: start; }
.fill-form { max-height: 68vh; overflow: auto; padding-right: 4px; }
.fill-preview { max-height: 68vh; overflow: auto; min-width: 0; }
.fill-preview .paper { max-width: 820px; margin: 0 auto; }
.fill-preview .paper.landscape { max-width: 1080px; }
.detail-group { border: 1px solid var(--line-soft); border-radius: 10px; padding: 6px 12px; margin-bottom: 10px; }
.detail-group summary { cursor: pointer; font-weight: 600; padding: 4px 0; }
/* 查看模式：无左侧表单，预览占满弹窗宽度、A4 居中，按钮在弹窗底部 footer 一行 */
.view-wrap .fill-preview { max-height: 72vh; }
.view-wrap .fill-preview .paper { max-width: 860px; margin: 0 auto; }
.view-wrap .fill-preview .paper.landscape { max-width: 1080px; }
@media (max-width: 860px) { .fill-split { grid-template-columns: 1fr; } }
.file-pick { display: inline-flex; align-items: center; padding: 6px 14px; border: 1px dashed var(--line); border-radius: 8px; cursor: pointer; font-size: 13px; background: var(--surface, #fff); }
.file-pick:hover { border-color: var(--pri); color: var(--pri); }
.file-pick.small { padding: 3px 10px; font-size: 12px; }
.field-cfg-row { display: flex; gap: 10px; align-items: center; flex-wrap: wrap; padding: 6px 0; border-bottom: 1px solid var(--line-soft); }
</style>
