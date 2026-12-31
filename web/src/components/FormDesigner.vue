<script setup>
import { ref, computed, watch } from 'vue'
import { useMessage } from 'naive-ui'
import api, { errMsg } from '../api'
import FormDesignPaper from './FormDesignPaper.vue'
import { parseDesign, normalizeDesign, blankCell, designFields } from './formDesign'

const props = defineProps({
  show: { type: Boolean, default: false },
  template: { type: Object, default: null } // null=新建；否则编辑该 design 模板（保存发布新版本）
})
const emit = defineEmits(['update:show', 'saved'])
const message = useMessage()

const name = ref('')
const code = ref('')
const desc = ref('')
const design = ref(parseDesign(null))
const fieldCfg = ref({}) // name -> {type,required,optionsText,default,auto}
const sel = ref({ r: 0, c: 0 })
const saving = ref(false)

const TYPE_OPTS = [
  { label: '文本', value: 'text' }, { label: '多行文本', value: 'textarea' },
  { label: '日期', value: 'date' }, { label: '数字', value: 'number' }, { label: '下拉选项', value: 'select' }
]
const AUTO_OPTS = [
  { label: '不自动带入', value: null }, { label: '当前用户姓名', value: 'user' },
  { label: '所属部门', value: 'department' }, { label: '今天日期', value: 'today' }
]
const KIND_OPTS = [
  { label: '固定文本标签', value: 'label' }, { label: '字段（填写）', value: 'field' },
  { label: '空白', value: 'blank' }, { label: '签名区', value: 'sign' }
]
const ALIGN_OPTS = [
  { label: '左对齐', value: 'left' }, { label: '居中', value: 'center' }, { label: '右对齐', value: 'right' }
]

function defaultDesign() {
  const L = (t) => ({ ...blankCell('label'), text: t, bold: true, bg: '#f2f6f3' })
  const F = (n, cs = 1) => ({ ...blankCell('field'), field: n, colspan: cs })
  const H = () => ({ ...blankCell(), hidden: true })
  return normalizeDesign({
    title: '宜宾规划设计咨询集团有限公司', subtitle: '申请表',
    titleSize: 18, subtitleSize: 16, fontSize: 14, cellPadding: 9,
    colWidths: [22, 28, 22, 28], remark: '',
    rows: [
      { height: 48, cells: [L('申请事由'), F('申请事由', 3), H(), H()] },
      { height: 44, cells: [L('申请部门'), F('申请部门'), L('申请人'), F('申请人')] },
      { height: 110, cells: [{ ...blankCell('sign'), text: '部门负责人意见：', colspan: 2 }, H(),
        { ...blankCell('sign'), text: '分管领导意见：', colspan: 2 }, H()] }
    ]
  })
}

watch(() => props.show, (v) => {
  if (!v) return
  const t = props.template
  name.value = t?.name || ''
  code.value = t?.code || ''
  desc.value = t?.desc || ''
  design.value = t ? parseDesign(t.designJson) : defaultDesign()
  fieldCfg.value = {}
  try {
    for (const f of JSON.parse(t?.fieldsJson || '[]'))
      fieldCfg.value[f.name] = { ...f, optionsText: (f.options || []).join('、') }
  } catch { /* ignore */ }
  sel.value = { r: 0, c: 0 }
})

const cols = computed(() => design.value.colWidths.length)
const cell = computed(() => design.value.rows[sel.value.r]?.cells[sel.value.c] || blankCell())
const fields = computed(() => designFields(design.value))
function cfgOf(n) {
  if (!fieldCfg.value[n])
    fieldCfg.value[n] = { name: n, type: 'text', required: false, optionsText: '', default: '', auto: null }
  return fieldCfg.value[n]
}

// ---------- 表格结构操作 ----------
function addRow() {
  const at = Math.min(sel.value.r + 1, design.value.rows.length)
  design.value.rows.splice(at, 0, { height: 44, cells: Array.from({ length: cols.value }, () => blankCell()) })
  sel.value = { r: at, c: 0 }
}
function delRow() {
  if (design.value.rows.length <= 1) { message.warning('至少保留一行'); return }
  design.value.rows.splice(sel.value.r, 1)
  sel.value.r = Math.max(0, Math.min(sel.value.r, design.value.rows.length - 1))
}
function addCol() {
  design.value.colWidths.push(20)
  for (const row of design.value.rows) row.cells.push(blankCell())
}
function delCol() {
  if (cols.value <= 1) { message.warning('至少保留一列'); return }
  const c = sel.value.c
  design.value.colWidths.splice(c, 1)
  for (const row of design.value.rows) {
    row.cells.splice(c, 1)
    for (const cell2 of row.cells) if (cell2.colspan > 1) cell2.colspan = Math.min(cell2.colspan, cols.value)
  }
  sel.value.c = Math.max(0, Math.min(c, cols.value - 1))
}
function mergeRight() {
  const { r, c } = sel.value
  const cur = cell.value
  const nextIdx = c + (cur.colspan || 1)
  const next = design.value.rows[r].cells[nextIdx]
  if (!next || next.hidden) { message.warning('右边没有可合并的单元格'); return }
  cur.colspan = (cur.colspan || 1) + (next.colspan || 1)
  for (let i = nextIdx; i < c + cur.colspan; i++) design.value.rows[r].cells[i].hidden = true
}
function mergeDown() {
  const { r, c } = sel.value
  const cur = cell.value
  const belowRow = design.value.rows[r + (cur.rowspan || 1)]
  const below = belowRow?.cells[c]
  if (!below || below.hidden) { message.warning('下边没有可合并的单元格'); return }
  if ((below.colspan || 1) !== (cur.colspan || 1)) { message.warning('上下单元格列宽不一致，不能纵向合并'); return }
  cur.rowspan = (cur.rowspan || 1) + (below.rowspan || 1)
  for (let rr = r + 1; rr < r + cur.rowspan; rr++)
    for (let cc = c; cc < c + (cur.colspan || 1); cc++)
      if (design.value.rows[rr]) design.value.rows[rr].cells[cc].hidden = true
}
function splitCell() {
  const { r, c } = sel.value
  const cur = cell.value
  for (let rr = r; rr < r + (cur.rowspan || 1); rr++)
    for (let cc = c; cc < c + (cur.colspan || 1); cc++) {
      const x = design.value.rows[rr]?.cells[cc]
      if (x && !(rr === r && cc === c)) { x.hidden = false; x.kind = 'blank'; x.text = ''; x.field = '' }
    }
  cur.colspan = 1; cur.rowspan = 1
}
function setKind(kind) {
  cell.value.kind = kind
  if (kind === 'field' && !cell.value.field) cell.value.field = cell.value.text?.trim() || '新字段'
  if (kind === 'label' && !cell.value.text) cell.value.text = cell.value.field || '标签'
}

async function save() {
  if (!name.value.trim()) { message.warning('请填写模板名称'); return }
  if (!fields.value.length) { message.warning('设计里没有字段单元格，请至少放一个字段'); return }
  const fieldsPayload = fields.value.map(n => {
    const f = cfgOf(n)
    return {
      name: n, type: f.type, required: !!f.required,
      options: f.type === 'select' ? f.optionsText.split(/[、,，]/).map(s => s.trim()).filter(Boolean) : null,
      default: f.default || null, auto: f.auto || null
    }
  })
  saving.value = true
  try {
    await api.post('/forms/templates/design', {
      templateId: props.template?.id || null, name: name.value, code: code.value, desc: desc.value,
      designJson: JSON.stringify(design.value), fields: fieldsPayload
    })
    message.success(props.template ? '已发布新版本，旧记录版式不变' : '在线设计模板已创建')
    emit('update:show', false)
    emit('saved')
  } catch (e) { message.error(errMsg(e)) } finally { saving.value = false }
}
</script>

<template>
  <n-modal :mask-closable="false" :show="show" preset="card"
    :title="template ? `在线设计「${template.name}」（保存发布新版本）` : '新建在线设计模板'"
    style="width:1280px;max-width:97vw;border-radius:16px" @update:show="emit('update:show', $event)">
    <div style="display:flex;gap:8px;flex-wrap:wrap;margin-bottom:12px">
      <n-input v-model:value="name" placeholder="模板名称" style="width:220px" />
      <n-input v-model:value="code" placeholder="编号前缀（如 YY）" style="width:140px" />
      <n-input v-model:value="desc" placeholder="说明" style="width:300px" />
      <div style="flex:1"></div>
      <n-button size="small" @click="addRow">+ 行</n-button>
      <n-button size="small" @click="delRow">删行</n-button>
      <n-button size="small" @click="addCol">+ 列</n-button>
      <n-button size="small" @click="delCol">删列</n-button>
      <n-button size="small" @click="mergeRight">向右合并</n-button>
      <n-button size="small" @click="mergeDown">向下合并</n-button>
      <n-button size="small" @click="splitCell">拆分</n-button>
    </div>
    <div class="designer-split">
      <div class="designer-canvas">
        <FormDesignPaper :design="design" :selected="sel" selectable @select="sel = $event" />
        <div class="small faint" style="margin-top:8px">画布即打印版式：点选单元格后在右侧改内容与样式，字号/对齐/列宽所见即所得。</div>
      </div>
      <div class="designer-side">
        <h4>版式</h4>
        <n-form label-placement="left" label-width="86" size="small">
          <n-form-item label="大标题"><n-input v-model:value="design.title" /></n-form-item>
          <n-form-item label="副标题"><n-input v-model:value="design.subtitle" /></n-form-item>
          <n-form-item label="标题字号">
            <n-input-number v-model:value="design.titleSize" :min="12" :max="28" style="width:90px" />
            <span class="small faint" style="margin:0 6px">副</span>
            <n-input-number v-model:value="design.subtitleSize" :min="11" :max="24" style="width:90px" />
          </n-form-item>
          <n-form-item label="正文字号">
            <n-input-number v-model:value="design.fontSize" :min="11" :max="20" style="width:90px" />
            <span class="small faint" style="margin:0 6px">内边距</span>
            <n-input-number v-model:value="design.cellPadding" :min="2" :max="24" style="width:90px" />
          </n-form-item>
          <n-form-item label="列宽%">
            <div style="display:flex;gap:6px;flex-wrap:wrap">
              <n-input-number v-for="(w, i) in design.colWidths" :key="i" v-model:value="design.colWidths[i]"
                :min="5" :max="90" style="width:76px" />
            </div>
          </n-form-item>
          <n-form-item label="备注行"><n-input v-model:value="design.remark" placeholder="表格下方备注（可空）" /></n-form-item>
        </n-form>
        <h4>选中单元格（第 {{ sel.r + 1 }} 行第 {{ sel.c + 1 }} 列）</h4>
        <n-form label-placement="left" label-width="86" size="small">
          <n-form-item label="类型">
            <n-select :value="cell.kind" :options="KIND_OPTS" @update:value="setKind" />
          </n-form-item>
          <n-form-item v-if="cell.kind === 'field'" label="字段名">
            <n-input v-model:value="cell.field" placeholder="如：用印事由" />
          </n-form-item>
          <n-form-item :label="cell.kind === 'field' ? '固定文字' : '文字'">
            <n-input v-model:value="cell.text" type="textarea" :autosize="{ minRows: 1, maxRows: 4 }"
              :placeholder="cell.kind === 'field' ? '可空；可写 {{字段名}} 混排' : '单元格文字'" />
          </n-form-item>
          <n-form-item label="对齐/加粗">
            <n-select v-model:value="cell.align" :options="ALIGN_OPTS" style="width:110px" />
            <n-checkbox v-model:checked="cell.bold" style="margin-left:12px">加粗</n-checkbox>
          </n-form-item>
          <n-form-item label="字号/底色">
            <n-input-number v-model:value="cell.fontSize" :min="0" :max="24" style="width:90px" placeholder="0=正文" />
            <input type="color" :value="cell.bg || '#ffffff'" style="margin-left:10px;width:44px;height:30px;border:none;background:none"
              @input="cell.bg = $event.target.value" />
            <n-button size="tiny" @click="cell.bg = ''">无底色</n-button>
          </n-form-item>
          <n-form-item label="行高">
            <n-input-number v-model:value="design.rows[sel.r].height" :min="0" :max="400" style="width:110px" />
            <span class="small faint" style="margin-left:8px">px，0=自动</span>
          </n-form-item>
        </n-form>
        <h4>字段配置（{{ fields.length }} 个）</h4>
        <div v-for="n in fields" :key="n" class="field-cfg">
          <b>{{ n }}</b>
          <n-select v-model:value="cfgOf(n).type" :options="TYPE_OPTS" size="small" style="width:104px" />
          <n-checkbox v-model:checked="cfgOf(n).required" size="small">必填</n-checkbox>
          <n-input v-if="cfgOf(n).type === 'select'" v-model:value="cfgOf(n).optionsText" size="small"
            placeholder="选项、分隔" style="width:150px" />
          <n-select v-model:value="cfgOf(n).auto" :options="AUTO_OPTS" size="small" style="width:132px" />
        </div>
        <div v-if="!fields.length" class="small faint">还没有字段：点选单元格把类型改成「字段（填写）」。</div>
      </div>
    </div>
    <template #footer>
      <div style="display:flex;justify-content:flex-end;gap:10px">
        <n-button @click="emit('update:show', false)">取消</n-button>
        <n-button type="primary" :loading="saving" @click="save">{{ template ? '发布新版本' : '创建模板' }}</n-button>
      </div>
    </template>
  </n-modal>
</template>

<style scoped>
.designer-split { display: grid; grid-template-columns: 1fr 380px; gap: 18px; align-items: start; }
.designer-canvas { max-height: 72vh; overflow: auto; }
.designer-side { max-height: 72vh; overflow: auto; padding-right: 4px; }
.designer-side h4 { margin: 14px 0 8px; font-size: 14px; }
.designer-side h4:first-child { margin-top: 0; }
.field-cfg { display: flex; gap: 8px; align-items: center; flex-wrap: wrap; padding: 6px 0; border-bottom: 1px solid var(--line-soft); font-size: 13px; }
@media (max-width: 960px) { .designer-split { grid-template-columns: 1fr; } }
</style>
