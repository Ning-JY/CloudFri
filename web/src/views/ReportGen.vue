<script setup>
import { ref, computed, onMounted, h } from 'vue'
import { useMessage, NSelect } from 'naive-ui'
import api, { errMsg } from '../api'
import Pager from '../components/Pager.vue'
import { usePager } from '../composables/usePager'

// 报告生成（自 EnterpriseMS「报告生成」页原样移植，工作流与口径保持一致）：
// 导入 Excel（多 Sheet）→ 点左侧子节点看映射预览、给每列选字段 → 确认映射解析全部 Sheet →
// 勾选项目 + 筛选 → 生成报告预览 → 套内置 Word 模板导出。Excel 结构约定（与 EM 相同）：
// 第 2 行 A 列是项目名（支持「父\子」两级）、第 3 行是表头、数据从第 6 行开始。
const message = useMessage()

const FIELDS = ['项目编码', '项目名称', '计量单位', '送审金额', '审定金额', '审核差额', '审核原因',
  '送审工程量', '审定工程量', '工程量差额', '送审单价', '审定单价', '单价差额']
// EM 的默认列映射（0 基列序号 → 字段）：第 1 列默认是序号，不映射
const DEFAULT_MAP = { 1: '项目编码', 2: '项目名称', 4: '计量单位', 5: '送审工程量', 6: '送审单价', 8: '送审金额', 9: '审定工程量', 10: '审定单价', 11: '审定金额', 12: '工程量差额', 13: '审核差额', 14: '审核原因' }
const REASON_OPTIONS = ['工程量调整', '综合单价调整', '工程量及综合单价调整', '送审清单漏项', '图纸无该项内容', '设计变更', '材料调整', '其他']

const workbookSheets = ref([])   // [{ name, data: any[][] }]
const sheetsStore = ref([])      // [{ sheetIdx, sheetName, parsedRows }]
const parents = ref([])          // [{ name, childrenIds }]
const childNodes = ref([])       // [{ id, label, sheetIdx, parentName }]
const checkedKeys = ref([])      // n-tree 勾选（含父键，取子集时过滤）
const currentChildId = ref(null)
const isMapped = ref(false)
const mappingOpen = ref(true)
const colFields = ref([])        // 当前预览 Sheet 每列选中的字段（'' = 未识别）
const previewHeaders = ref([])
const previewSamples = ref([])

const filterForm = ref({ type: '', mode: 'all', min: '', max: '' })
const currentFilter = ref({ type: '', mode: 'all', min: 0, max: 0 })

const templates = ref([])
const tplId = ref(null)
const exporting = ref(false)
const showPreview = ref(false)
const generated = ref(false)  // 已生成预览或导出过
const helpOpen = ref(false)
const parseStats = ref({ skipped: 0, total: 0 })  // 解析时跳过的行数（项目编码为空）
const projName = ref('')       // 报告工程名称（可手填，空则按勾选项目自动）
const reportDate = ref('')     // 报告日期（默认北京时间今天）
// 报告内容自定义：勾选字段同时决定预览文字与导出 Word 的列，选择存本地
const REPORT_FIELDS = [
  { k: 'submitQty', label: '送审工程量' }, { k: 'approveQty', label: '审定工程量' },
  { k: 'submitPrice', label: '送审单价' }, { k: 'approvePrice', label: '审定单价' },
  { k: 'submit', label: '送审金额' }, { k: 'approve', label: '审定金额' },
  { k: 'diff', label: '差额' }, { k: 'reason', label: '审核原因' }
]
const SIMPLE_FIELDS = ['submit', 'approve', 'diff', 'reason']
const reportFields = ref(loadReportFields())
function loadReportFields() {
  try {
    const v = JSON.parse(localStorage.getItem('cloudfri_report_fields') || 'null')
    if (Array.isArray(v) && v.length) return v.filter(k => REPORT_FIELDS.some(f => f.k === k))
  } catch {}
  return REPORT_FIELDS.map(f => f.k)
}
function setReportFields(keys) {
  reportFields.value = keys
  try { localStorage.setItem('cloudfri_report_fields', JSON.stringify(keys)) } catch {}
}
function toggleReportField(k, on) {
  const set = new Set(reportFields.value)
  on ? set.add(k) : set.delete(k)
  setReportFields(REPORT_FIELDS.map(f => f.k).filter(x => set.has(x)))
}
const isFullPreset = computed(() => reportFields.value.length === REPORT_FIELDS.length)
const isSimplePreset = computed(() => reportFields.value.length === SIMPLE_FIELDS.length &&
  SIMPLE_FIELDS.every(k => reportFields.value.includes(k)))
function beijingToday() {
  return new Date(Date.now() + 8 * 3600 * 1000).toISOString().slice(0, 10)
}
// 审核原因人工修改存本地（按项目编码+名称），重新导入同一文件时自动套回
function loadReasonOverrides() {
  try { return JSON.parse(localStorage.getItem('cloudfri_report_reasons') || '{}') } catch { return {} }
}
const previewSections = ref([])  // [{ label, lines: [{ text, diff }] }]

const pager = usePager(15)

const treeData = computed(() => parents.value.map(p => ({
  key: 'parent_' + p.name,
  label: p.name,
  children: p.childrenIds.map(cid => {
    const ch = childNodes.value.find(c => c.id === cid)
    return { key: cid, label: ch ? ch.label : cid }
  })
})))
const currentChild = computed(() => childNodes.value.find(c => c.id === currentChildId.value) || null)
const currentRows = computed(() => {
  const ch = currentChild.value
  if (!isMapped.value || !ch || !sheetsStore.value[ch.sheetIdx]) return []
  return filterRows(sheetsStore.value[ch.sheetIdx].parsedRows)
})
const pagedRows = computed(() => pager.slice(currentRows.value))
const checkedChildren = computed(() => childNodes.value.filter(c => checkedKeys.value.includes(c.id)))
// 顶部步骤条：1 导入 Excel → 2 确认映射 → 3 勾选项目 → 4 生成报告
const steps = computed(() => [
  { label: '导入 Excel', done: workbookSheets.value.length > 0,
    hint: workbookSheets.value.length ? `已导入 ${workbookSheets.value.length} 个工作表` : '上传多 Sheet 工作簿' },
  { label: '确认映射', done: isMapped.value,
    hint: isMapped.value ? '映射已确认' : '为每列选择字段后确认' },
  { label: '勾选项目', done: checkedChildren.value.length > 0,
    hint: checkedChildren.value.length ? `已勾选 ${checkedChildren.value.length} 个项目` : '在左侧勾选要生成报告的项目' },
  { label: '生成报告', done: generated.value,
    hint: generated.value ? '已生成，可导出 Word' : '预览后导出 Word' }
])
const currentStep = computed(() => {
  const i = steps.value.findIndex(s => !s.done)
  return i === -1 ? steps.value.length : i
})

function parseMoney(v) {
  const n = parseFloat(String(v ?? '').replace(/,/g, '').replace(/￥/g, ''))
  return isNaN(n) ? 0 : n
}
function f2(v) { return Number(v || 0).toFixed(2) }
function parseParentChild(a2) {
  if (!a2) return null
  const s = String(a2).trim()
  if (!s) return null
  if (s.indexOf('\\') > -1) {
    const parts = s.split('\\')
    return { parent: parts[0].trim(), child: parts.slice(1).join('\\').trim() || parts[parts.length - 1].trim() }
  }
  return { parent: null, child: s }
}
function filterRows(rows) {
  const { type, mode, min, max } = currentFilter.value
  return (rows || []).filter(d => {
    if (type === 'inc' && d.diff <= 0) return false
    if (type === 'dec' && d.diff >= 0) return false
    if (mode === 'gt') return d.diff > min
    if (mode === 'lt') return d.diff < min
    if (mode === 'between') return d.diff >= min && d.diff <= max
    if (mode === 'abs') return Math.abs(d.diff) > min
    return true
  })
}

// ── 导入 Excel ──────────────────────────────────────────────
const fileInput = ref(null)
function pickFile() { fileInput.value?.click() }
async function onFileChange(e) {
  const file = e.target.files?.[0]
  e.target.value = ''
  if (!file) return
  try {
    const XLSX = await import('xlsx')
    const buffer = await file.arrayBuffer()
    const wb = XLSX.read(buffer, { type: 'array' })
    const sheets = []
    for (const name of wb.SheetNames) {
      const data = XLSX.utils.sheet_to_json(wb.Sheets[name], { header: 1, defval: '' })
      if (data.length >= 3) sheets.push({ name, data })
    }
    if (!sheets.length) { message.error('无有效工作表（每个 Sheet 至少需要 3 行数据）'); return }
    workbookSheets.value = sheets
    sheetsStore.value = []
    isMapped.value = false
    generated.value = false
    checkedKeys.value = []
    currentChildId.value = null
    buildTree()
    if (childNodes.value.length) onChildClick(childNodes.value[0].id)
    message.success(`已导入 ${sheets.length} 个工作表`)
  } catch (err) {
    message.error('导入失败：' + (err?.message || err))
  }
}
function buildTree() {
  const parentMap = new Map()
  const children = []
  workbookSheets.value.forEach((sheet, sIdx) => {
    const a2 = (sheet.data[1] && sheet.data[1][0]) || ''
    const parsed = parseParentChild(a2)
    if (!parsed) return
    const cid = `child_${sIdx}`
    children.push({ id: cid, label: parsed.child || '未命名', sheetIdx: sIdx, parentName: parsed.parent })
    const pKey = parsed.parent || '未分组'
    if (!parentMap.has(pKey)) parentMap.set(pKey, { name: pKey, childrenIds: [] })
    parentMap.get(pKey).childrenIds.push(cid)
  })
  childNodes.value = children
  parents.value = [...parentMap.values()]
}

// ── 子节点点击：切换映射预览 + 明细 ────────────────────────
function onChildClick(cid) {
  const child = childNodes.value.find(c => c.id === cid)
  if (!child) return
  currentChildId.value = cid
  const sheet = workbookSheets.value[child.sheetIdx]
  if (sheet) {
    previewHeaders.value = sheet.data[2] || []
    previewSamples.value = sheet.data.slice(3, 13)
    // 映射只在列数变化时按默认重置，切换子节点保留用户已改的映射（映射应用于全部 Sheet）
    if (colFields.value.length !== previewHeaders.value.length)
      colFields.value = previewHeaders.value.map((_, i) => DEFAULT_MAP[i] || '')
    mappingOpen.value = true
  }
  pager.reset()
}
function onTreeSelect(keys) {
  const key = keys?.[0]
  if (key && childNodes.value.some(c => c.id === key)) onChildClick(key)
}
function onColFieldChange(idx, val) {
  colFields.value[idx] = val || ''
  if (!val) return
  // 同一字段只能映射到一列：更左侧的列优先，后出现的重复选择清掉（与 EM 相同）
  const seen = new Map()
  colFields.value = colFields.value.map((f, i) => {
    if (!f) return f
    if (seen.has(f)) return ''
    seen.set(f, i)
    return f
  })
}
function isMappedCol(i) { return !!colFields.value[i] }

// ── 确认映射：解析全部 Sheet ───────────────────────────────
function confirmMapping() {
  if (!previewHeaders.value.length) { message.warning('请先导入 Excel 并点击左侧子节点'); return }
  const mapping = {}
  FIELDS.forEach(f => { mapping[f] = -1 })
  colFields.value.forEach((f, i) => { if (f && mapping[f] !== undefined) mapping[f] = i })
  if (mapping['项目名称'] === -1 || mapping['送审金额'] === -1) {
    message.error('至少需要映射「项目名称」和「送审金额」')
    return
  }
  const store = []
  const overrides = loadReasonOverrides()
  let skipped = 0
  workbookSheets.value.forEach((sheet, sIdx) => {
    const parsed = []
    for (const row of sheet.data.slice(5)) {
      if (!row.length || (row.length === 1 && !row[0])) continue
      const code = row[mapping['项目编码']]
      if (code === undefined || code === null || code === '') { skipped++; continue }
      const name = mapping['项目名称'] !== -1 && row[mapping['项目名称']] ? String(row[mapping['项目名称']]) : ''
      const unit = mapping['计量单位'] !== -1 && row[mapping['计量单位']] ? String(row[mapping['计量单位']]) : ''
      const submitQty = mapping['送审工程量'] !== -1 ? parseMoney(row[mapping['送审工程量']]) : 0
      const approveQty = mapping['审定工程量'] !== -1 ? parseMoney(row[mapping['审定工程量']]) : 0
      const volDiff = mapping['工程量差额'] !== -1 ? parseMoney(row[mapping['工程量差额']]) : (approveQty - submitQty)
      const submitPrice = mapping['送审单价'] !== -1 ? parseMoney(row[mapping['送审单价']]) : 0
      const approvePrice = mapping['审定单价'] !== -1 ? parseMoney(row[mapping['审定单价']]) : 0
      const priceDiff = mapping['单价差额'] !== -1 ? parseMoney(row[mapping['单价差额']]) : (approvePrice - submitPrice)
      const submit = parseMoney(row[mapping['送审金额']])
      const approve = mapping['审定金额'] !== -1 ? parseMoney(row[mapping['审定金额']]) : 0
      const diff = mapping['审核差额'] !== -1 ? parseMoney(row[mapping['审核差额']]) : (approve - submit)
      let reason = mapping['审核原因'] !== -1 && row[mapping['审核原因']] ? String(row[mapping['审核原因']]) : ''
      let auto = false
      if (!reason.trim()) {
        auto = true
        if (submitQty === 0) reason = '送审清单漏项'
        else if (approveQty === 0) reason = '图纸无该项内容'
        else if (priceDiff !== 0 && volDiff !== 0) reason = '工程量及综合单价调整'
        else if (priceDiff !== 0) reason = '综合单价调整'
        else if (volDiff !== 0) reason = '工程量调整'
        else reason = '无调整'
      }
      const ov = overrides[String(code).trim() + '|' + name.trim()]
      if (ov) { reason = ov; auto = false }
      parsed.push({
        code: String(code).trim(), name: name.trim(), unit,
        submit, approve, diff, submitQty, approveQty, volDiff,
        submitPrice, approvePrice, priceDiff, reason, auto
      })
    }
    store[sIdx] = { sheetIdx: sIdx, sheetName: sheet.name, parsedRows: parsed }
  })
  sheetsStore.value = store
  parseStats.value = { skipped, total: store.reduce((n, sh) => n + (sh?.parsedRows.length || 0), 0) }
  isMapped.value = true
  mappingOpen.value = false
  pager.reset()
  const totalRows = store.reduce((s, sh) => s + (sh?.parsedRows.length || 0), 0)
  message.success(`映射完成！共加载 ${store.length} 个 Sheet，共 ${totalRows} 条明细` + (skipped ? `，跳过 ${skipped} 行（项目编码为空）` : ''))
}

// ── 校验汇总与导出范围 ─────────────────────────────────────
const validation = computed(() => {
  let submit = 0, approve = 0, diff = 0, diffBad = 0, amtBad = 0, rows = 0
  for (const sh of sheetsStore.value) {
    if (!sh) continue
    for (const r of sh.parsedRows) {
      rows++; submit += r.submit; approve += r.approve; diff += r.diff
      if (Math.abs(r.diff - (r.approve - r.submit)) > 0.01) diffBad++
      const amtBadRow = (r.submitQty && r.submitPrice && Math.abs(r.submitQty * r.submitPrice - r.submit) > 1) ||
        (r.approveQty && r.approvePrice && Math.abs(r.approveQty * r.approvePrice - r.approve) > 1)
      if (amtBadRow) amtBad++
    }
  }
  return { rows, submit, approve, diff, diffBad, amtBad }
})
const filterDesc = computed(() => {
  const { type, mode, min, max } = currentFilter.value
  const parts = []
  if (type === 'inc') parts.push('只看审增')
  if (type === 'dec') parts.push('只看审减')
  if (mode === 'gt') parts.push(`差额 > ${min}`)
  if (mode === 'lt') parts.push(`差额 < ${min}`)
  if (mode === 'between') parts.push(`差额 ${min} ~ ${max}`)
  if (mode === 'abs') parts.push(`|差额| > ${min}`)
  return parts.length ? parts.join('、') : '无筛选'
})
const exportScope = computed(() => {
  let rows = 0, submit = 0, approve = 0, diff = 0
  for (const child of checkedChildren.value) {
    const sheet = sheetsStore.value[child.sheetIdx]
    if (!sheet) continue
    for (const r of filterRows(sheet.parsedRows)) { rows++; submit += r.submit; approve += r.approve; diff += r.diff }
  }
  return { projects: checkedChildren.value.length, rows, submit, approve, diff }
})

// ── 筛选 ────────────────────────────────────────────────────
function applyFilters() {
  if (!isMapped.value || !currentChildId.value) { message.warning('请先确认映射并选择左侧子节点'); return }
  currentFilter.value = {
    type: filterForm.value.type || '',
    mode: filterForm.value.mode || 'all',
    min: parseFloat(filterForm.value.min) || 0,
    max: parseFloat(filterForm.value.max) || 0
  }
  pager.reset()
}
function resetFilters() {
  filterForm.value = { type: '', mode: 'all', min: '', max: '' }
  currentFilter.value = { type: '', mode: 'all', min: 0, max: 0 }
  pager.reset()
}

// ── 报告预览与导出 ─────────────────────────────────────────
function buildSections() {
  const sections = []
  for (const child of checkedChildren.value) {
    const sheet = sheetsStore.value[child.sheetIdx]
    if (!sheet || !sheet.parsedRows.length) continue
    const rows = filterRows(sheet.parsedRows)
    if (!rows.length) continue
    sections.push({
      label: child.label,
      subtotal: {
        submit: rows.reduce((n, r) => n + r.submit, 0),
        approve: rows.reduce((n, r) => n + r.approve, 0),
        diff: rows.reduce((n, r) => n + r.diff, 0)
      },
      lines: rows.map((item, idx) => {
        const typeText = item.diff > 0 ? '审增' : (item.diff < 0 ? '审减' : '无调整')
        const parts = []
        for (const f of REPORT_FIELDS) {
          if (!reportFields.value.includes(f.k)) continue
          if (f.k === 'submitQty') parts.push(`送审工程量 ${f2(item.submitQty)}${item.unit}`)
          else if (f.k === 'approveQty') parts.push(`审定工程量 ${f2(item.approveQty)}${item.unit}`)
          else if (f.k === 'submitPrice') parts.push(`送审单价 ${f2(item.submitPrice)} 元/${item.unit}`)
          else if (f.k === 'approvePrice') parts.push(`审定单价 ${f2(item.approvePrice)} 元/${item.unit}`)
          else if (f.k === 'submit') parts.push(`送审金额 ${f2(item.submit)} 元`)
          else if (f.k === 'approve') parts.push(`审定金额 ${f2(item.approve)} 元`)
          else if (f.k === 'diff') parts.push(`${typeText}金额 ${f2(Math.abs(item.diff))} 元`)
          else if (f.k === 'reason') parts.push(`${typeText}原因：${item.reason}`)
        }
        return { diff: item.diff, text: `${idx + 1}. ${item.name}` + (parts.length ? '：' + parts.join('，') : '') }
      })
    })
  }
  return sections
}
function previewReport() {
  if (!isMapped.value) { message.warning('请先确认映射'); return }
  if (!checkedChildren.value.length) { message.warning('请勾选至少一个子节点'); return }
  const sections = buildSections()
  if (!sections.length) { message.warning('所选节点在当前筛选条件下无数据'); return }
  previewSections.value = sections
  showPreview.value = true
  generated.value = true
}
async function exportWord() {
  if (!checkedChildren.value.length) { message.warning('请勾选至少一个子节点'); return }
  if (!tplId.value) { message.warning('请先在上方选择模板'); return }
  const allRows = []
  let submitTotal = 0, approveTotal = 0, diffTotal = 0, projCount = 0
  for (const child of checkedChildren.value) {
    const sheet = sheetsStore.value[child.sheetIdx]
    if (!sheet) continue
    const rows = filterRows(sheet.parsedRows)
    if (!rows.length) continue
    projCount++
    rows.forEach(item => {
      allRows.push({
        name: item.name, unit: item.unit,
        submitQty: f2(item.submitQty), submitPrice: f2(item.submitPrice), submit: f2(item.submit),
        approveQty: f2(item.approveQty), approvePrice: f2(item.approvePrice), approve: f2(item.approve),
        diff: f2(item.diff), reason: item.reason
      })
      submitTotal += item.submit; approveTotal += item.approve; diffTotal += item.diff
    })
  }
  if (!allRows.length) { message.warning('所选节点在当前筛选条件下无数据'); return }
  allRows.forEach((r, i) => { r['序号'] = i + 1 })
  // 导出列随「报告内容」勾选增减，序号/项目名称/计量单位固定保留
  const excelColumns = [
    { columnName: '序号', fieldName: '序号' },
    { columnName: 'name', fieldName: '项目名称' },
    { columnName: 'unit', fieldName: '计量单位' },
    ...REPORT_FIELDS.filter(f => reportFields.value.includes(f.k))
      .map(f => ({ columnName: f.k, fieldName: f.label }))
  ]
  const excelRows = allRows.map(r => ({
    '序号': String(r['序号']), name: r.name, unit: r.unit,
    submitQty: r.submitQty, submitPrice: r.submitPrice, submit: r.submit,
    approveQty: r.approveQty, approvePrice: r.approvePrice, approve: r.approve,
    diff: r.diff, reason: r.reason
  }))
  const today = reportDate.value || beijingToday()
  const payload = {
    templateId: tplId.value,
    supplementaryFields: {
      '工程名称': projName.value.trim() || (checkedChildren.value.length === 1 ? checkedChildren.value[0].label : checkedChildren.value.map(c => c.label).join('、')),
      '报告日期': today,
      '送审合计': f2(submitTotal),
      '审定合计': f2(approveTotal),
      '审减合计': f2(diffTotal),
      '项目数': String(projCount)
    },
    excelColumns,
    excelRows
  }
  exporting.value = true
  try {
    const { data } = await api.post('/reportgen/generate', payload, { responseType: 'blob' })
    const a = document.createElement('a')
    a.href = URL.createObjectURL(data)
    a.download = `造价审核报告_${(projName.value.trim() || checkedChildren.value[0]?.label || '报告').replace(/[\\/:*?"<>|]/g, '')}_${today}.docx`
    a.click()
    URL.revokeObjectURL(a.href)
    generated.value = true
    message.success('已生成报告')
  } catch (e) {
    message.error(errMsg(e, '生成失败'))
  } finally { exporting.value = false }
}

function reasonOptionsFor(row) {
  const opts = REASON_OPTIONS.map(o => ({ label: o, value: o }))
  if (row.reason && !REASON_OPTIONS.includes(row.reason)) opts.unshift({ label: row.reason, value: row.reason })
  return opts
}
function onReasonChange(row, v) {
  row.reason = v || ''; row.auto = false
  const ov = loadReasonOverrides()
  ov[row.code + '|' + row.name] = row.reason
  try { localStorage.setItem('cloudfri_report_reasons', JSON.stringify(ov)) } catch {}
}

const detailColumns = computed(() => [
  { title: '项目编码', key: 'code', width: 110, ellipsis: { tooltip: true } },
  { title: '项目名称', key: 'name', width: 160, ellipsis: { tooltip: true } },
  { title: '单位', key: 'unit', width: 56, align: 'center' },
  { title: '送审工程量', key: 'submitQty', width: 88, align: 'right', render: r => f2(r.submitQty) },
  { title: '送审单价(元)', key: 'submitPrice', width: 96, align: 'right', render: r => f2(r.submitPrice) },
  { title: '审定工程量', key: 'approveQty', width: 88, align: 'right', render: r => f2(r.approveQty) },
  { title: '审定单价(元)', key: 'approvePrice', width: 96, align: 'right', render: r => f2(r.approvePrice) },
  { title: '送审金额(元)', key: 'submit', width: 100, align: 'right', render: r => f2(r.submit) },
  { title: '审定金额(元)', key: 'approve', width: 100, align: 'right', render: r => f2(r.approve) },
  {
    title: '差额(元)', key: 'diff', width: 96, align: 'right',
    render: r => h('span', { style: { color: r.diff > 0 ? '#d03050' : (r.diff < 0 ? '#18a058' : 'var(--faint)'), fontWeight: 600 } }, f2(r.diff))
  },
  {
    title: '审核原因', key: 'reason', width: 170,
    render: r => h(NSelect, {
      value: r.reason, size: 'small', filterable: true, tag: true,
      options: reasonOptionsFor(r),
      style: r.auto ? 'opacity:.65' : '',
      'onUpdate:value': (v) => onReasonChange(r, v)
    })
  }
])

const typeOptions = [
  { label: '全部', value: '' },
  { label: '审增', value: 'inc' },
  { label: '审减', value: 'dec' }
]
const modeOptions = [
  { label: '无限制', value: 'all' },
  { label: '差额 >', value: 'gt' },
  { label: '差额 <', value: 'lt' },
  { label: '介于', value: 'between' },
  { label: '|差额| >', value: 'abs' }
]
const fieldOptions = computed(() => [
  { label: '未识别', value: '' },
  ...FIELDS.map(f => ({ label: f, value: f }))
])
const tplOptions = computed(() => templates.value.map(t => ({ label: t.category ? `${t.name}（${t.category}）` : t.name, value: t.id })))

onMounted(async () => {
  reportDate.value = beijingToday()
  try {
    const { data } = await api.get('/reportgen/templates')
    templates.value = Array.isArray(data) ? data : []
    if (templates.value.length) tplId.value = templates.value[0].id
  } catch { templates.value = [] }
})
</script>

<template>
  <div>
    <!-- 步骤条 -->
    <div class="card rg-steps" style="margin-bottom:14px">
      <div v-for="(st, i) in steps" :key="st.label" class="rg-step"
        :class="{ done: st.done, current: i === currentStep }">
        <div class="rg-step-dot">
          <svg v-if="st.done" viewBox="0 0 24 24" width="14" height="14" fill="none" stroke="currentColor" stroke-width="3" stroke-linecap="round" stroke-linejoin="round"><polyline points="20 6 9 17 4 12"/></svg>
          <span v-else>{{ i + 1 }}</span>
        </div>
        <div class="rg-step-text">
          <div class="rg-step-label">{{ st.label }}</div>
          <div class="rg-step-hint">{{ st.hint }}</div>
        </div>
        <div v-if="i < steps.length - 1" class="rg-step-line" :class="{ done: st.done }"></div>
      </div>
    </div>

    <!-- 工具栏 -->
    <div class="card" style="margin-bottom:14px">
      <div style="display:flex;align-items:center;gap:10px;flex-wrap:wrap">
        <input ref="fileInput" type="file" accept=".xlsx,.xls" style="display:none" @change="onFileChange" />
        <n-button type="primary" @click="pickFile">
          <svg viewBox="0 0 24 24" width="14" height="14" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" style="margin-right:4px;vertical-align:-2px"><path d="M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4"/><polyline points="17 8 12 3 7 8"/><line x1="12" y1="3" x2="12" y2="15"/></svg>
          导入 Excel
        </n-button>
        <n-button :disabled="!isMapped || !checkedChildren.length" @click="previewReport">
          <svg viewBox="0 0 24 24" width="14" height="14" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" style="margin-right:4px;vertical-align:-2px"><path d="M14 3H7a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V8z"/><path d="M14 3v5h5"/></svg>
          生成报告
        </n-button>
        <span class="small mut">模板</span>
        <n-select v-model:value="tplId" :options="tplOptions" style="width:200px" :placeholder="templates.length ? '选择模板' : '（无可用模板）'" />
        <span class="small faint">导入后请在下方字段映射卡片中完成映射，再点击「确认映射」</span>
        <div style="flex:1"></div>
        <n-button @click="helpOpen = true">操作说明</n-button>
      </div>
      <div v-if="isMapped && checkedChildren.length" class="small mut" style="margin-top:10px">
        将导出 <b>{{ exportScope.projects }}</b> 个项目、<b>{{ exportScope.rows }}</b> 条明细
        （当前筛选：{{ filterDesc }}）；送审合计 {{ f2(exportScope.submit) }} 元，审定合计 {{ f2(exportScope.approve) }} 元，差额合计 {{ f2(exportScope.diff) }} 元
      </div>
    </div>

    <!-- 报告内容自定义 -->
    <div class="card" style="margin-bottom:14px">
      <div style="display:flex;align-items:center;gap:10px;flex-wrap:wrap">
        <span style="font-weight:700">报告内容</span>
        <span class="small faint">勾选的字段会出现在预览和导出的 Word 里，选择会被记住</span>
        <div style="flex:1"></div>
        <n-button size="small" :type="isFullPreset ? 'primary' : 'default'" :ghost="isFullPreset" @click="setReportFields(REPORT_FIELDS.map(f => f.k))">完整版</n-button>
        <n-button size="small" :type="isSimplePreset ? 'primary' : 'default'" :ghost="isSimplePreset" @click="setReportFields([...SIMPLE_FIELDS])">简版</n-button>
      </div>
      <div style="display:flex;gap:8px;flex-wrap:wrap;margin-top:12px">
        <label v-for="f in REPORT_FIELDS" :key="f.k" class="rg-chk" :class="{ off: !reportFields.includes(f.k) }">
          <n-checkbox :checked="reportFields.includes(f.k)" @update:checked="v => toggleReportField(f.k, v)" />
          {{ f.label }}
        </label>
      </div>
      <div style="display:flex;align-items:center;gap:10px;flex-wrap:wrap;margin-top:12px">
        <span class="small mut">工程名称</span>
        <n-input v-model:value="projName" placeholder="留空按勾选项目自动填写" style="width:280px" />
        <span class="small mut">报告日期</span>
        <n-input v-model:value="reportDate" type="date" style="width:170px" />
      </div>
    </div>

    <!-- 操作说明弹窗 -->
    <n-modal :mask-closable="false" v-model:show="helpOpen" preset="card" title="操作说明" style="width:min(640px,94vw);border-radius:16px">
      <ol class="small mut" style="margin:0;padding-left:20px;line-height:2">
        <li>点击「导入 Excel」上传工作簿（支持多 Sheet）。</li>
        <li>点击左侧树形结构中的子节点，右侧将自动显示该 Sheet 的字段映射预览表。</li>
        <li>在映射预览表中为每列选择正确的字段类型（项目编码、项目名称、送审金额等），同一字段只能映射到一列，已映射列高亮显示；映射应用于全部 Sheet，切换子节点不会重置。</li>
        <li>点击映射卡片底部的「确认映射」，系统将解析所有 Sheet 数据并自动折叠映射卡片，下方会显示校验汇总。</li>
        <li>勾选左侧项目（父节点可批量全选/全不选子节点），用于后续生成报告。</li>
        <li>使用筛选栏（审增/减、差额条件）过滤审核明细；筛选同时影响导出的报告，工具栏下方会显示将导出的范围。</li>
        <li>在「报告内容」里勾选报告要包含的字段（完整版/简版一键切换），预览与导出 Word 同步。</li>
        <li>点击「生成报告」预览选中项目的审核结果，可导出 Word 文档。</li>
        <li>审核原因可下拉选择或手动输入，修改后实时生效并记在本地，重新导入同一文件自动套回。</li>
      </ol>
      <p class="small faint" style="margin:8px 0 0">提示：每个 Sheet 第 2 行 A 列支持「父\子」格式，将自动生成两级树结构；第 3 行为表头，数据从第 6 行开始读取。</p>
    </n-modal>

    <div class="rg-layout">
      <!-- 左：项目结构树 -->
      <div class="card" style="align-self:start">
        <div style="font-weight:700;margin-bottom:10px">项目结构</div>
        <n-tree v-if="treeData.length" block-line checkable cascade :data="treeData"
          :checked-keys="checkedKeys" :selected-keys="currentChildId ? [currentChildId] : []"
          default-expand-all
          @update:checked-keys="k => checkedKeys = k"
          @update:selected-keys="onTreeSelect" />
        <div v-else class="faint small" style="text-align:center;padding:22px 0">请先导入 Excel</div>
        <p class="small faint" style="margin:10px 0 0">勾选后生成报告包含数据</p>
      </div>

      <!-- 右：筛选 + 映射 + 明细 -->
      <div style="display:flex;flex-direction:column;gap:14px;min-width:0">
        <div class="card">
          <div style="display:flex;align-items:center;gap:10px;flex-wrap:wrap">
            <span class="small mut">审增/减</span>
            <n-select v-model:value="filterForm.type" :options="typeOptions" style="width:96px" />
            <span class="small mut">条件</span>
            <n-select v-model:value="filterForm.mode" :options="modeOptions" style="width:110px" />
            <n-input v-model:value="filterForm.min" :placeholder="filterForm.mode === 'between' ? '最小值' : '数值'" type="number" style="width:100px" :disabled="filterForm.mode === 'all'" />
            <n-input v-model:value="filterForm.max" placeholder="最大值" type="number" style="width:100px" :disabled="filterForm.mode !== 'between'" />
            <n-button type="primary" @click="applyFilters">筛选</n-button>
            <n-button @click="resetFilters">重置</n-button>
          </div>
        </div>

        <div class="card">
          <div style="display:flex;align-items:center;cursor:pointer" @click="mappingOpen = !mappingOpen">
            <span style="font-weight:700">字段映射</span>
            <span class="small faint" style="margin-left:8px">应用于全部 Sheet，切换子节点不重置</span>
            <span class="small faint" style="margin-left:8px">{{ mappingOpen ? '（点击收起）' : '（点击展开）' }}</span>
          </div>
          <div v-show="mappingOpen" style="margin-top:12px">
            <div v-if="!previewHeaders.length" class="small mut" style="background:var(--green-soft, #e2efe7);border-radius:8px;padding:10px 12px">
              请先导入 Excel，然后点击左侧子节点切换预览
            </div>
            <div v-else class="mapping-scroll">
              <table class="map-table">
                <thead>
                  <tr>
                    <th v-for="(hd, i) in previewHeaders" :key="i" :class="{ 'hl-col': isMappedCol(i) }">
                      <n-select :value="colFields[i]" :options="fieldOptions" size="small" style="width:118px"
                        @update:value="v => onColFieldChange(i, v)" />
                    </th>
                  </tr>
                </thead>
                <tbody>
                  <tr v-for="(row, ri) in previewSamples" :key="ri">
                    <td v-for="(hd, i) in previewHeaders" :key="i" :class="{ 'hl-col': isMappedCol(i) }"
                      :title="row[i] !== undefined && row[i] !== '' ? String(row[i]) : ''">
                      {{ row[i] !== undefined ? String(row[i]) : '' }}
                    </td>
                  </tr>
                </tbody>
              </table>
            </div>
            <div style="display:flex;justify-content:flex-end;margin-top:12px">
              <n-button type="primary" @click="confirmMapping">确认映射</n-button>
            </div>
          </div>
        </div>

        <div v-if="isMapped" class="card">
          <div style="display:flex;align-items:center;gap:16px;flex-wrap:wrap" class="small">
            <span style="font-weight:700;font-size:14px">校验汇总</span>
            <span class="mut">共 {{ validation.rows }} 条</span>
            <span class="mut">送审合计 {{ f2(validation.submit) }} 元</span>
            <span class="mut">审定合计 {{ f2(validation.approve) }} 元</span>
            <span class="mut">差额合计 {{ f2(validation.diff) }} 元</span>
            <span v-if="parseStats.skipped" style="color:#d03050">跳过 {{ parseStats.skipped }} 行（项目编码为空）</span>
            <span v-if="validation.diffBad" style="color:#d03050">{{ validation.diffBad }} 条差额 ≠ 审定 − 送审</span>
            <span v-if="validation.amtBad" style="color:#d03050">{{ validation.amtBad }} 条工程量 × 单价 ≠ 金额</span>
            <span v-if="!parseStats.skipped && !validation.diffBad && !validation.amtBad" style="color:var(--pri)">勾稽无异常</span>
          </div>
        </div>

        <div class="card">
          <div style="display:flex;align-items:center;gap:8px;margin-bottom:10px">
            <span style="font-weight:700">审核明细</span>
            <span class="small faint">（当前：{{ currentChild ? currentChild.label : '未选择' }}）</span>
            <div style="flex:1"></div>
            <n-tag size="small" :bordered="false">{{ currentRows.length }}</n-tag>
          </div>
          <n-data-table :columns="detailColumns" scroll-x="1180" :data="pagedRows" :row-key="r => r.code + '|' + r.name"
            table-layout="fixed" size="small" :bordered="false" />
          <div v-if="!currentRows.length" class="faint small" style="text-align:center;padding:18px 0">暂无数据</div>
          <Pager v-model:page="pager.page.value" v-model:page-size="pager.pageSize.value" :total="currentRows.length" />
        </div>
      </div>
    </div>

    <!-- 报告预览 -->
    <n-modal :mask-closable="false" v-model:show="showPreview" preset="card" title="工程审核报告预览" style="width:min(1060px,94vw);border-radius:16px">
      <div style="max-height:65vh;overflow-y:auto;padding:2px 4px">
        <div v-for="(sec, si) in previewSections" :key="si" style="margin-bottom:16px">
          <div style="font-weight:700;border-bottom:1px solid var(--line);padding-bottom:5px;margin-bottom:8px">{{ sec.label }}</div>
          <div class="small mut" style="margin-bottom:6px">小计：送审 {{ f2(sec.subtotal.submit) }} 元，审定 {{ f2(sec.subtotal.approve) }} 元，差额 {{ f2(sec.subtotal.diff) }} 元</div>
          <ul style="margin:0;padding-left:18px;line-height:1.9">
            <li v-for="(ln, li) in sec.lines" :key="li" class="small">
              {{ ln.text }}
            </li>
          </ul>
        </div>
      </div>
      <template #footer>
        <div style="display:flex;justify-content:flex-end;gap:10px">
          <n-button @click="showPreview = false">关闭</n-button>
          <n-button type="primary" :loading="exporting" @click="exportWord">导出 Word</n-button>
        </div>
      </template>
    </n-modal>
  </div>
</template>

<style scoped>
.rg-steps { display: flex; align-items: flex-start; padding: 16px 20px; }
.rg-step { display: flex; align-items: flex-start; gap: 10px; flex: 1; min-width: 0; }
.rg-step:last-child { flex: 0 1 auto; }
.rg-step-dot { width: 28px; height: 28px; border-radius: 50%; flex: none; display: flex; align-items: center; justify-content: center;
  font-size: 13px; font-weight: 700; background: var(--pri-soft); color: var(--faint, #8a938a); border: 2px solid var(--line); }
.rg-step.current .rg-step-dot { border-color: var(--pri); color: var(--pri); background: #fff; }
.rg-step.done .rg-step-dot { background: var(--pri); border-color: var(--pri); color: #fff; }
.rg-step-label { font-weight: 700; font-size: 14px; line-height: 28px; white-space: nowrap; }
.rg-step.current .rg-step-label { color: var(--pri); }
.rg-step.done .rg-step-label { color: inherit; }
.rg-step-hint { font-size: 12px; color: var(--faint, #8a938a); margin-top: -4px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.rg-step-line { flex: 1; height: 2px; background: var(--line); margin: 13px 14px 0; min-width: 24px; }
.rg-step-line.done { background: var(--pri); }
@media (max-width: 900px) { .rg-step-hint { display: none; } .rg-step-line { margin: 13px 6px 0; } }
.rg-chk { display: inline-flex; align-items: center; gap: 6px; border: 1px solid var(--line); background: #fff;
  border-radius: 999px; padding: 5px 14px; cursor: pointer; user-select: none; font-size: 13px; }
.rg-chk.off { color: var(--faint); background: var(--pri-soft); }
body.dark .rg-chk { background: transparent; }
.rg-layout { display: grid; grid-template-columns: 264px 1fr; gap: 14px; align-items: start; }
@media (max-width: 900px) { .rg-layout { grid-template-columns: 1fr; } }
.mapping-scroll { overflow: auto; max-height: 420px; border: 1px solid var(--line); border-radius: 8px; }
.map-table { border-collapse: collapse; width: max-content; min-width: 100%; font-size: 12.5px; }
.map-table th, .map-table td { border: 1px solid var(--line); padding: 5px 7px; max-width: 180px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.map-table thead th { background: var(--card-2, #f4f6f4); position: sticky; top: 0; z-index: 1; }
.hl-col { background: #fff7e6 !important; }
body.dark .hl-col { background: rgba(217, 164, 31, .16) !important; }
</style>
