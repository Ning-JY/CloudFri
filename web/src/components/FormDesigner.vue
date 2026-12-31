<script setup>
import { ref, computed, watch } from 'vue'
import { useMessage } from 'naive-ui'
import api, { errMsg } from '../api'
import FormDesignPaper from './FormDesignPaper.vue'
import { parseDesign, normalizeDesign, blankCell, blankBlock, designFields, FONT_OPTS } from './formDesign'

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
const selBlock = ref(0)
const sel = ref({ block: 0, r: 0, c: 0 })
const saving = ref(false)

const TYPE_OPTS = [
  { label: '文本', value: 'text' }, { label: '多行文本', value: 'textarea' },
  { label: '日期', value: 'date' }, { label: '数字', value: 'number' }, { label: '下拉选项', value: 'select' },
  { label: '计算（自动）', value: 'calc' }
]
const CALC_OPTS = [
  { label: '求和', value: 'sum' }, { label: '金额大写', value: 'upper' }
]
const ORIENT_OPTS = [
  { label: '纵向 A4', value: 'portrait' }, { label: '横向 A4', value: 'landscape' }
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
const BLOCK_LABEL = { heading: '标题', text: '自由文本', table: '表格', sign: '签名栏' }

function defaultDesign() {
  const L = (t) => ({ ...blankCell('label'), text: t, bold: true, bg: '#f2f6f3' })
  const F = (n, cs = 1) => ({ ...blankCell('field'), field: n, colspan: cs })
  const H = () => ({ ...blankCell(), hidden: true })
  return normalizeDesign({
    fontSize: 14,
    blocks: [
      { type: 'heading', text: '宜宾规划设计咨询集团有限公司', fontSize: 18, marginBottom: 2 },
      { type: 'heading', text: '申请表', fontSize: 16, marginBottom: 14 },
      { type: 'table', colWidths: [22, 28, 22, 28], cellPadding: 9, rows: [
        { height: 48, cells: [L('申请事由'), F('申请事由', 3), H(), H()] },
        { height: 44, cells: [L('申请部门'), F('申请部门'), L('申请人'), F('申请人')] }
      ] },
      { type: 'sign', cols: [{ label: '部门负责人意见：' }, { label: '分管领导意见：' }], height: 110, showDate: true, bordered: true },
      { type: 'text', text: '备注：', font: '黑体', fontSize: 13, marginTop: 8, marginBottom: 0 }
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
      fieldCfg.value[f.name] = { ...f, optionsText: (f.options || []).join('、'),
        calcKind: f.calc?.kind || 'sum', calcFields: f.calc?.fields || [], calcField: f.calc?.field || null }
  } catch { /* ignore */ }
  selBlock.value = 0
  const ti = design.value.blocks.findIndex(b => b.type === 'table')
  sel.value = { block: Math.max(0, ti), r: 0, c: 0 }
})

const block = computed(() => design.value.blocks[selBlock.value] || null)
const table = computed(() => block.value?.type === 'table' ? block.value : null)
const cols = computed(() => table.value?.colWidths.length || 0)
const cell = computed(() => {
  const b = design.value.blocks[sel.value.block]
  return b?.type === 'table' ? (b.rows[sel.value.r]?.cells[sel.value.c] || blankCell()) : blankCell()
})
const fields = computed(() => designFields(design.value))
function cfgOf(n) {
  if (!fieldCfg.value[n])
    fieldCfg.value[n] = { name: n, type: 'text', required: false, optionsText: '', default: '', auto: null,
      calcKind: 'sum', calcFields: [], calcField: null }
  return fieldCfg.value[n]
}

// ---------- 区块操作 ----------
function addBlock(type) {
  const at = selBlock.value + 1
  design.value.blocks.splice(at, 0, blankBlock(type))
  selBlock.value = at
  if (type === 'table') sel.value = { block: at, r: 0, c: 0 }
}
function delBlock() {
  if (design.value.blocks.length <= 1) { message.warning('至少保留一个区块'); return }
  design.value.blocks.splice(selBlock.value, 1)
  selBlock.value = Math.max(0, Math.min(selBlock.value, design.value.blocks.length - 1))
}
function moveBlock(dir) {
  const i = selBlock.value, j = i + dir
  if (j < 0 || j >= design.value.blocks.length) return
  const [b] = design.value.blocks.splice(i, 1)
  design.value.blocks.splice(j, 0, b)
  selBlock.value = j
  if (sel.value.block === i) sel.value = { ...sel.value, block: j }
  else if (sel.value.block === j) sel.value = { ...sel.value, block: i }
}
function onSelectBlock(i) { selBlock.value = i }
function onSelectCell(s) { sel.value = s; selBlock.value = s.block }

// ---------- 表格结构操作（作用于选中表格区块） ----------
function addRow() {
  if (!table.value) return
  const at = Math.min((sel.value.block === selBlock.value ? sel.value.r : 0) + 1, table.value.rows.length)
  table.value.rows.splice(at, 0, { height: 44, cells: Array.from({ length: cols.value }, () => blankCell()) })
  sel.value = { block: selBlock.value, r: at, c: 0 }
}
function delRow() {
  if (!table.value) return
  if (table.value.rows.length <= 1) { message.warning('至少保留一行'); return }
  table.value.rows.splice(sel.value.r, 1)
  sel.value.r = Math.max(0, Math.min(sel.value.r, table.value.rows.length - 1))
}
function addCol() {
  if (!table.value) return
  table.value.colWidths.push(20)
  for (const row of table.value.rows) row.cells.push(blankCell())
}
function delCol() {
  if (!table.value) return
  if (cols.value <= 1) { message.warning('至少保留一列'); return }
  const c = sel.value.c
  table.value.colWidths.splice(c, 1)
  for (const row of table.value.rows) {
    row.cells.splice(c, 1)
    for (const cell2 of row.cells) if (cell2.colspan > 1) cell2.colspan = Math.min(cell2.colspan, cols.value)
  }
  sel.value.c = Math.max(0, Math.min(c, cols.value - 1))
}
function mergeRight() {
  const cur = cell.value
  const nextIdx = sel.value.c + (cur.colspan || 1)
  const next = table.value?.rows[sel.value.r]?.cells[nextIdx]
  if (!next || next.hidden) { message.warning('右边没有可合并的单元格'); return }
  cur.colspan = (cur.colspan || 1) + (next.colspan || 1)
  for (let i = nextIdx; i < sel.value.c + cur.colspan; i++) table.value.rows[sel.value.r].cells[i].hidden = true
}
function mergeDown() {
  const cur = cell.value
  const below = table.value?.rows[sel.value.r + (cur.rowspan || 1)]?.cells[sel.value.c]
  if (!below || below.hidden) { message.warning('下边没有可合并的单元格'); return }
  if ((below.colspan || 1) !== (cur.colspan || 1)) { message.warning('上下单元格列宽不一致，不能纵向合并'); return }
  cur.rowspan = (cur.rowspan || 1) + (below.rowspan || 1)
  for (let rr = sel.value.r + 1; rr < sel.value.r + cur.rowspan; rr++)
    for (let cc = sel.value.c; cc < sel.value.c + (cur.colspan || 1); cc++)
      if (table.value.rows[rr]) table.value.rows[rr].cells[cc].hidden = true
}
function splitCell() {
  const cur = cell.value
  for (let rr = sel.value.r; rr < sel.value.r + (cur.rowspan || 1); rr++)
    for (let cc = sel.value.c; cc < sel.value.c + (cur.colspan || 1); cc++) {
      const x = table.value?.rows[rr]?.cells[cc]
      if (x && !(rr === sel.value.r && cc === sel.value.c)) { x.hidden = false; x.kind = 'blank'; x.text = ''; x.field = '' }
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
  if (!fields.value.length) { message.warning('设计里没有字段，请至少放一个字段单元格或在文本里写 {{字段名}}'); return }
  const fieldsPayload = fields.value.map(n => {
    const f = cfgOf(n)
    return {
      name: n, type: f.type, required: f.type === 'calc' ? false : !!f.required,
      options: f.type === 'select' ? f.optionsText.split(/[、,，]/).map(s => s.trim()).filter(Boolean) : null,
      default: f.type === 'calc' ? null : (f.default || null),
      auto: f.type === 'calc' ? null : (f.auto || null),
      calc: f.type === 'calc'
        ? (f.calcKind === 'upper' ? { kind: 'upper', field: f.calcField } : { kind: 'sum', fields: f.calcFields })
        : null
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
    style="width:1320px;max-width:97vw;border-radius:16px" @update:show="emit('update:show', $event)">
    <div style="display:flex;gap:8px;flex-wrap:wrap;margin-bottom:12px">
      <n-input v-model:value="name" placeholder="模板名称" style="width:190px" />
      <n-input v-model:value="code" placeholder="编号前缀（如 YY）" style="width:140px" />
      <n-input v-model:value="desc" placeholder="说明" style="width:210px" />
      <n-select v-model:value="design.orientation" :options="ORIENT_OPTS" style="width:110px" />
      <div style="flex:1"></div>
      <span class="small faint" style="align-self:center">在选中区块下方插入：</span>
      <n-button size="small" @click="addBlock('heading')">+ 标题</n-button>
      <n-button size="small" @click="addBlock('text')">+ 自由文本</n-button>
      <n-button size="small" @click="addBlock('table')">+ 表格</n-button>
      <n-button size="small" @click="addBlock('sign')">+ 签名栏</n-button>
    </div>
    <div class="designer-split">
      <div class="designer-canvas">
        <FormDesignPaper :design="design" :selected="sel" :selected-block="selBlock" selectable
          @select="onSelectCell" @select-block="onSelectBlock" />
        <div class="small faint" style="margin-top:8px">画布即打印版式：点选区块/单元格后在右侧改内容与样式。页面由标题、自由文本、表格、签名栏区块自上而下拼成。</div>
      </div>
      <div class="designer-side">
        <h4>区块（{{ design.blocks.length }} 个）</h4>
        <div v-for="(b, i) in design.blocks" :key="i" class="block-row" :class="{ on: i === selBlock }" @click="onSelectBlock(i)">
          <span class="block-tag">{{ BLOCK_LABEL[b.type] }}</span>
          <span class="block-desc">{{ b.type === 'table' ? `${b.rows.length} 行 × ${b.colWidths.length} 列`
            : b.type === 'sign' ? b.cols.map(c => c.label).join(' / ')
            : (b.text || '').split('\n')[0] }}</span>
        </div>
        <div style="display:flex;gap:6px;margin:8px 0 4px">
          <n-button size="tiny" @click="moveBlock(-1)">上移</n-button>
          <n-button size="tiny" @click="moveBlock(1)">下移</n-button>
          <n-button size="tiny" type="error" ghost @click="delBlock">删除区块</n-button>
        </div>

        <template v-if="block && (block.type === 'heading' || block.type === 'text')">
          <h4>{{ BLOCK_LABEL[block.type] }}设置</h4>
          <n-form label-placement="left" label-width="86" size="small">
            <n-form-item label="文字">
              <n-input v-model:value="block.text" type="textarea" :autosize="{ minRows: 2, maxRows: 8 }"
                placeholder="可多行；可写 {{字段名}} 混排填写值" />
            </n-form-item>
            <n-form-item label="字体">
              <n-select v-model:value="block.font" :options="FONT_OPTS" style="width:150px" />
              <n-input-number v-model:value="block.fontSize" :min="10" :max="32" style="width:90px;margin-left:8px" />
              <span class="small faint" style="margin-left:6px">px</span>
            </n-form-item>
            <n-form-item label="对齐/加粗">
              <n-select v-model:value="block.align" :options="ALIGN_OPTS" style="width:110px" />
              <n-checkbox v-model:checked="block.bold" style="margin-left:12px">加粗</n-checkbox>
              <n-checkbox v-model:checked="block.italic" style="margin-left:8px">斜体</n-checkbox>
            </n-form-item>
            <n-form-item v-if="block.type === 'text'" label="行距">
              <n-input-number v-model:value="block.lineHeight" :min="1" :max="3" :step="0.1" style="width:90px" />
            </n-form-item>
            <n-form-item label="上下间距">
              <n-input-number v-model:value="block.marginTop" :min="0" :max="60" style="width:90px" />
              <span class="small faint" style="margin:0 6px">/</span>
              <n-input-number v-model:value="block.marginBottom" :min="0" :max="60" style="width:90px" />
              <span class="small faint" style="margin-left:6px">px</span>
            </n-form-item>
          </n-form>
        </template>

        <template v-if="block && block.type === 'sign'">
          <h4>签名栏设置</h4>
          <n-form label-placement="left" label-width="86" size="small">
            <n-form-item label="列数">
              <n-input-number :value="block.cols.length" :min="1" :max="4" style="width:90px"
                @update:value="v => { while (block.cols.length < v) block.cols.push({ label: '意见：' }); block.cols.length = v }" />
            </n-form-item>
            <n-form-item v-for="(c, i) in block.cols" :key="i" :label="`第${i + 1}列标签`">
              <n-input v-model:value="c.label" type="textarea" :autosize="{ minRows: 1, maxRows: 4 }" />
            </n-form-item>
            <n-form-item label="行高">
              <n-input-number v-model:value="block.height" :min="50" :max="400" style="width:110px" />
              <span class="small faint" style="margin-left:8px">px</span>
            </n-form-item>
            <n-form-item label="字体">
              <n-select v-model:value="block.font" :options="FONT_OPTS" style="width:150px" />
              <n-input-number v-model:value="block.fontSize" :min="10" :max="24" style="width:90px;margin-left:8px" />
            </n-form-item>
            <n-form-item label="选项">
              <n-checkbox v-model:checked="block.showDate">带签字/日期行</n-checkbox>
              <n-checkbox v-model:checked="block.bordered" style="margin-left:12px">带边框</n-checkbox>
              <n-checkbox v-model:checked="block.bold" style="margin-left:12px">标签加粗</n-checkbox>
            </n-form-item>
          </n-form>
        </template>

        <template v-if="table">
          <h4>表格设置</h4>
          <div style="display:flex;gap:6px;flex-wrap:wrap;margin-bottom:10px">
            <n-button size="tiny" @click="addRow">+ 行</n-button>
            <n-button size="tiny" @click="delRow">删行</n-button>
            <n-button size="tiny" @click="addCol">+ 列</n-button>
            <n-button size="tiny" @click="delCol">删列</n-button>
            <n-button size="tiny" @click="mergeRight">向右合并</n-button>
            <n-button size="tiny" @click="mergeDown">向下合并</n-button>
            <n-button size="tiny" @click="splitCell">拆分</n-button>
          </div>
          <n-form label-placement="left" label-width="86" size="small">
            <n-form-item label="列宽%">
              <div style="display:flex;gap:6px;flex-wrap:wrap">
                <n-input-number v-for="(w, i) in table.colWidths" :key="i" v-model:value="table.colWidths[i]"
                  :min="5" :max="90" style="width:76px" />
              </div>
            </n-form-item>
            <n-form-item label="内边距">
              <n-input-number v-model:value="table.cellPadding" :min="2" :max="24" style="width:90px" />
              <span class="small faint" style="margin:0 6px">正文字号</span>
              <n-input-number v-model:value="design.fontSize" :min="11" :max="20" style="width:90px" />
            </n-form-item>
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
            <n-form-item label="字体">
              <n-select v-model:value="cell.font" :options="FONT_OPTS" style="width:150px" />
              <n-input-number v-model:value="cell.fontSize" :min="0" :max="28" style="width:90px;margin-left:8px" placeholder="0=正文" />
            </n-form-item>
            <n-form-item label="对齐/加粗">
              <n-select v-model:value="cell.align" :options="ALIGN_OPTS" style="width:110px" />
              <n-checkbox v-model:checked="cell.bold" style="margin-left:12px">加粗</n-checkbox>
              <n-checkbox v-model:checked="cell.italic" style="margin-left:8px">斜体</n-checkbox>
            </n-form-item>
            <n-form-item label="底色/行高">
              <input type="color" :value="cell.bg || '#ffffff'" style="width:44px;height:30px;border:none;background:none"
                @input="cell.bg = $event.target.value" />
              <n-button size="tiny" @click="cell.bg = ''">无底色</n-button>
              <n-input-number v-model:value="table.rows[sel.r].height" :min="0" :max="400" style="width:100px;margin-left:10px" />
              <span class="small faint" style="margin-left:6px">行高px</span>
            </n-form-item>
          </n-form>
        </template>

        <h4>字段配置（{{ fields.length }} 个）</h4>
        <div v-for="n in fields" :key="n" class="field-cfg">
          <b>{{ n }}</b>
          <n-select v-model:value="cfgOf(n).type" :options="TYPE_OPTS" size="small" style="width:104px" />
          <template v-if="cfgOf(n).type === 'calc'">
            <n-select v-model:value="cfgOf(n).calcKind" :options="CALC_OPTS" size="small" style="width:96px" />
            <n-select v-if="cfgOf(n).calcKind === 'sum'" v-model:value="cfgOf(n).calcFields" multiple clearable
              :options="fields.filter(x => x !== n).map(x => ({ label: x, value: x }))"
              placeholder="选择求和字段" size="small" style="width:220px" />
            <n-select v-else v-model:value="cfgOf(n).calcField" clearable
              :options="fields.filter(x => x !== n).map(x => ({ label: x, value: x }))"
              placeholder="选择金额字段" size="small" style="width:160px" />
          </template>
          <template v-else>
            <n-checkbox v-model:checked="cfgOf(n).required" size="small">必填</n-checkbox>
            <n-input v-if="cfgOf(n).type === 'select'" v-model:value="cfgOf(n).optionsText" size="small"
              placeholder="选项、分隔" style="width:150px" />
            <n-select v-model:value="cfgOf(n).auto" :options="AUTO_OPTS" size="small" style="width:132px" />
          </template>
        </div>
        <div v-if="!fields.length" class="small faint">还没有字段：表格单元格改成「字段（填写）」，或在自由文本里写 {{字段名}}。</div>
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
.designer-split { display: grid; grid-template-columns: minmax(0, 1fr) 400px; gap: 18px; align-items: start; }
.designer-canvas { max-height: 72vh; overflow: auto; min-width: 0; }
.designer-side { max-height: 72vh; overflow: auto; padding-right: 4px; min-width: 0; }
.designer-side h4 { margin: 14px 0 8px; font-size: 14px; }
.designer-side h4:first-child { margin-top: 0; }
.block-row { display: flex; gap: 8px; align-items: center; padding: 6px 8px; border: 1px solid var(--line-soft); border-radius: 8px; margin-bottom: 6px; cursor: pointer; font-size: 13px; }
.block-row.on { border-color: #4a6cf7; background: rgba(74, 108, 247, .07); }
.block-tag { flex: none; font-weight: 600; color: #4a6cf7; }
.block-desc { color: var(--muted, #888); overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.field-cfg { display: flex; gap: 8px; align-items: center; flex-wrap: wrap; padding: 6px 0; border-bottom: 1px solid var(--line-soft); font-size: 13px; }
@media (max-width: 960px) { .designer-split { grid-template-columns: 1fr; } }
</style>
