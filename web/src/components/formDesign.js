// 在线设计流程模板：区块模型设计结构与渲染。设计画布、填写预览、打印共用同一份 HTML 生成，保证所见即所得。
// 区块类型：heading 标题 / text 自由文本段落 / table 表格 / sign 签名栏。旧版纯表格结构（title+rows+remark）自动转区块。
export const esc = (s) => String(s ?? '').replace(/[&<>"']/g,
  c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]))

export const FONT_OPTS = [
  { label: '默认（雅黑）', value: '' },
  { label: '黑体', value: '黑体' },
  { label: '宋体', value: '宋体' },
  { label: '仿宋', value: '仿宋' },
  { label: '楷体', value: '楷体' },
  { label: '微软雅黑', value: '微软雅黑' },
  // 商业字体不随系统分发：本机装了按原字体显示，没装回退宋体
  { label: '方正小标宋简体', value: '方正小标宋简体' }
]
// 字体名 → CSS font-family（带英文回退，打印/无该字体时近似）
export function fontCss(font) {
  if (!font) return ''
  const map = {
    '黑体': "'SimHei','黑体','Microsoft YaHei',sans-serif",
    '宋体': "'SimSun','宋体',serif",
    '仿宋': "'FangSong','仿宋','STFangsong',serif",
    '楷体': "'KaiTi','楷体','STKaiti',serif",
    '微软雅黑': "'Microsoft YaHei','微软雅黑',sans-serif",
    '方正小标宋简体': "'方正小标宋简体','FZXiaoBiaoSong-B05S',SimSun,serif",
    '方正小标宋': "'方正小标宋简体','FZXiaoBiaoSong-B05S',SimSun,serif",
    'FZXiaoBiaoSong-B05S': "'方正小标宋简体','FZXiaoBiaoSong-B05S',SimSun,serif"
  }
  return map[font] || `'${font}',sans-serif`
}

export function parseDesign(json) {
  try {
    const d = typeof json === 'string' ? JSON.parse(json || '{}') : (json || {})
    return normalizeDesign(d)
  } catch { return normalizeDesign({}) }
}

export function blankCell(kind = 'blank') {
  return { kind, text: '', field: '', colspan: 1, rowspan: 1, hidden: false,
    align: 'left', valign: 'top', bold: false, italic: false, font: '', fontSize: 0, bg: '' }
}

export function blankBlock(type) {
  if (type === 'heading') return { type, text: '标题', font: '', fontSize: 18, bold: true, italic: false, align: 'center', marginTop: 0, marginBottom: 10 }
  if (type === 'text') return { type, text: '在此输入文字，可多行，可写 {{字段名}} 混排', font: '', fontSize: 14, bold: false, italic: false, align: 'left', lineHeight: 1.7, marginTop: 8, marginBottom: 8 }
  if (type === 'sign') return { type, cols: [{ label: '部门负责人意见：' }, { label: '分管领导意见：' }],
    height: 110, showDate: true, bordered: true, font: '', fontSize: 14, bold: false }
  return { type: 'table', colWidths: [22, 28, 22, 28], cellPadding: 9,
    rows: [{ height: 48, cells: [{ ...blankCell('label'), text: '项目', bold: true, bg: '#f2f6f3' },
      { ...blankCell('field'), field: '新字段', colspan: 3 },
      { ...blankCell(), hidden: true }, { ...blankCell(), hidden: true }] }] }
}

function normalizeRows(rows, cols) {
  const out = []
  for (const row of rows || []) {
    const cells = []
    for (const c of row.cells || []) {
      const cell = { ...blankCell(c.kind || 'label'), ...c }
      cell.colspan = Math.max(1, cell.colspan || 1)
      cell.rowspan = Math.max(1, cell.rowspan || 1)
      if (cell.hidden && cell.colspan > 1) {
        for (let i = 0; i < cell.colspan; i++) cells.push({ ...blankCell(), hidden: true })
      } else cells.push(cell)
    }
    while (cells.length < cols) cells.push(blankCell())
    out.push({ height: row.height || 0, cells: cells.slice(0, cols) })
  }
  if (!out.length) out.push({ height: 44, cells: Array.from({ length: cols }, () => blankCell()) })
  return out
}

function normalizeBlock(b) {
  const base = blankBlock(b?.type || 'text')
  const out = { ...base, ...(b || {}) }
  if (out.type === 'table') {
    out.colWidths = (out.colWidths?.length ? out.colWidths : [22, 28, 22, 28]).map(w => Math.max(1, +w || 10))
    out.cellPadding = out.cellPadding ?? 9
    out.rows = normalizeRows(out.rows, out.colWidths.length)
  }
  if (out.type === 'sign') {
    out.cols = (out.cols?.length ? out.cols : [{ label: '签字：' }])
      .map(c => typeof c === 'string' ? { label: c } : { label: c?.label || '' })
    out.height = out.height || 110
    out.showDate = out.showDate !== false
    out.bordered = out.bordered !== false
  }
  return out
}

// 归一化：新版 blocks 直接用；旧版 title/subtitle/rows/remark 转成 heading+table+text 区块
export function normalizeDesign(d) {
  const out = { version: 2, fontSize: d.fontSize || 14,
    orientation: d.orientation === 'landscape' ? 'landscape' : 'portrait', blocks: [] }
  if (Array.isArray(d.blocks) && d.blocks.length) {
    out.blocks = d.blocks.map(normalizeBlock)
    return out
  }
  if (d.title) out.blocks.push(normalizeBlock({ type: 'heading', text: d.title, fontSize: d.titleSize || 18, marginBottom: 2 }))
  if (d.subtitle) out.blocks.push(normalizeBlock({ type: 'heading', text: d.subtitle, fontSize: d.subtitleSize || 16, marginBottom: 14 }))
  out.blocks.push(normalizeBlock({ type: 'table', colWidths: d.colWidths, cellPadding: d.cellPadding, rows: d.rows }))
  if (d.remark) out.blocks.push(normalizeBlock({ type: 'text', text: d.remark, fontSize: Math.max(11, out.fontSize - 1), marginTop: 8, marginBottom: 0 }))
  return out
}

export function designFields(design) {
  const names = []
  const add = (n) => { n = (n || '').trim(); if (n && !names.includes(n)) names.push(n) }
  const scan = (text) => { for (const m of String(text || '').matchAll(/\{\{\s*([^{}]+?)\s*\}\}/g)) add(m[1]) }
  for (const b of design.blocks) {
    if (b.type === 'table') {
      for (const row of b.rows) for (const c of row.cells) {
        if (c.hidden) continue
        if (c.kind === 'field') add(c.field)
        scan(c.text)
      }
    } else scan(b.text)
  }
  return names
}

function fillText(text, data, emptyGrey = true) {
  return esc(text).replace(/\{\{\s*([^{}]+?)\s*\}\}/g, (m, name) => {
    const v = data?.[name.trim()]
    return v != null && String(v).trim() !== ''
      ? `<span class="ffv">${esc(v).replace(/\n/g, '<br>')}</span>`
      : (emptyGrey ? `<span class="ffe">${esc(name.trim())}</span>` : '')
  }).replace(/\n/g, '<br>')
}

function textStyle(b, baseSize) {
  const s = [`text-align:${b.align || 'left'}`, `font-size:${b.fontSize || baseSize}px`,
    `line-height:${b.lineHeight || 1.6}`]
  if (b.font) s.push(`font-family:${fontCss(b.font)}`)
  if (b.bold) s.push('font-weight:700')
  if (b.italic) s.push('font-style:italic')
  s.push(`margin:${b.marginTop ?? 0}px 0 ${b.marginBottom ?? 0}px`)
  return s.join(';')
}

function tableHtml(b, design, data, opts, bi) {
  const total = b.colWidths.reduce((a, x) => a + x, 0) || 100
  let html = `<table class="design-tab" style="width:100%;border-collapse:collapse;table-layout:fixed;font-size:${design.fontSize}px;line-height:1.7;color:#222">`
  html += '<colgroup>' + b.colWidths.map(w => `<col style="width:${(w / total * 100).toFixed(2)}%">`).join('') + '</colgroup>'
  b.rows.forEach((row, r) => {
    html += '<tr>'
    row.cells.forEach((c, ci) => {
      if (c.hidden) return
      const sel = opts.selected && opts.selected.block === bi && opts.selected.r === r && opts.selected.c === ci
      const styles = [
        `padding:${b.cellPadding}px ${b.cellPaddingX ?? 12}px`,
        `vertical-align:${c.valign === 'center' ? 'middle' : c.valign === 'bottom' ? 'bottom' : 'top'}`,
        'word-break:break-all', `text-align:${c.align || 'left'}`
      ]
      // Excel 转设计带入的逐边边框优先，否则统一细边框
      if (c.borders) {
        for (const side of ['top', 'right', 'bottom', 'left'])
          styles.push(`border-${side}:${c.borders[side] || 'none'}`)
      } else styles.push('border:1px solid #666')
      if (row.height) styles.push(`height:${row.height}px`)
      if (c.bg) styles.push(`background:${c.bg}`)
      if (c.bold) styles.push('font-weight:700')
      if (c.italic) styles.push('font-style:italic')
      if (c.font) styles.push(`font-family:${fontCss(c.font)}`)
      if (c.fontSize) styles.push(`font-size:${c.fontSize}px`)
      if (sel) styles.push('outline:2px solid #4a6cf7;outline-offset:-2px;background:rgba(74,108,247,.08)')
      let content = ''
      if (c.kind === 'field') {
        if (c.text) content = fillText(c.text, data, !opts.forPrint)
        else {
          const v = data?.[c.field]
          content = v != null && String(v).trim() !== ''
            ? `<span class="ffv">${esc(v).replace(/\n/g, '<br>')}</span>`
            : (opts.forPrint ? '&nbsp;' : `<span class="ffe">${esc(c.field || '字段')}</span>`)
        }
      } else if (Array.isArray(c.sumFields) && c.sumFields.length) {
        // Excel SUM 小计格：随填写实时求和
        const sum = c.sumFields.reduce((a, n) => {
          const v = parseFloat(String(data?.[n] ?? '').replace(/[,￥¥\s]/g, ''))
          return a + (isNaN(v) ? 0 : v)
        }, 0)
        content = `<span class="ffv">${sum.toLocaleString('zh-CN', { minimumFractionDigits: 2, maximumFractionDigits: 2 })}</span>`
      } else if (c.kind === 'sign') {
        content = fillText(c.text || '', data, !opts.forPrint) +
          `<div style="margin-top:34px;text-align:right;color:#999;font-size:12px">签字：　　　　　　日期：　　　　　</div>`
      } else {
        content = fillText(c.text || '', data, !opts.forPrint) || '&nbsp;'
      }
      html += `<td data-b="${bi}" data-r="${r}" data-c="${ci}" colspan="${c.colspan || 1}" rowspan="${c.rowspan || 1}" style="${styles.join(';')}">${content}</td>`
    })
    html += '</tr>'
  })
  return html + '</table>'
}

function signHtml(b, design) {
  const n = b.cols.length
  const border = b.bordered ? 'border:1px solid #666' : 'border:none'
  const font = b.font ? `font-family:${fontCss(b.font)};` : ''
  let html = `<table class="design-tab" style="width:100%;border-collapse:collapse;table-layout:fixed;font-size:${b.fontSize || design.fontSize}px;line-height:1.7;color:#222;${font}">`
  html += '<colgroup>' + b.cols.map(() => `<col style="width:${(100 / n).toFixed(2)}%">`).join('') + '</colgroup><tr>'
  for (const col of b.cols) {
    html += `<td style="${border};padding:9px 12px;vertical-align:top;height:${b.height}px;word-break:break-all${b.bold ? ';font-weight:700' : ''}">` +
      esc(col.label).replace(/\n/g, '<br>') +
      (b.showDate ? `<div style="margin-top:${Math.max(20, b.height - 66)}px;text-align:right;color:#999;font-size:12px">签字：　　　　　　日期：　　　　　</div>` : '') +
      '</td>'
  }
  return html + '</tr></table>'
}

// 生成 A4 版式 HTML（内联样式，屏幕预览与打印一致）。
// opts.selected={block,r,c} 高亮表格单元格；opts.selectedBlock 高亮区块（设计器用）。
export function designHtml(design, data = {}, opts = {}) {
  let html = ''
  design.blocks.forEach((b, bi) => {
    let inner = ''
    if (b.type === 'heading' || b.type === 'text') {
      inner = `<div style="${textStyle(b, design.fontSize)}">${fillText(b.text || '', data, !opts.forPrint) || '&nbsp;'}</div>`
    } else if (b.type === 'table') inner = tableHtml(b, design, data, opts, bi)
    else if (b.type === 'sign') inner = signHtml(b, design)
    if (opts.selectable) {
      const sel = opts.selectedBlock === bi
      html += `<div data-block="${bi}" style="position:relative;${sel ? 'outline:2px dashed #4a6cf7;outline-offset:3px;' : ''}">${inner}</div>`
    } else html += inner
  })
  // 横向纸张标记：打印按 landscape 出纸，预览纸面加宽
  return `<div class="design-page" data-orient="${design.orientation === 'landscape' ? 'landscape' : 'portrait'}">${html}</div>`
}
