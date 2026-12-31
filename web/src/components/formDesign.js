// 在线设计流程模板：设计结构与渲染。设计画布、填写预览、打印共用同一份 HTML 生成，保证所见即所得。
export const esc = (s) => String(s ?? '').replace(/[&<>"']/g,
  c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]))

export function parseDesign(json) {
  try {
    const d = typeof json === 'string' ? JSON.parse(json || '{}') : (json || {})
    return normalizeDesign(d)
  } catch { return normalizeDesign({}) }
}

export function blankCell(kind = 'blank') {
  return { kind, text: '', field: '', colspan: 1, rowspan: 1, hidden: false, align: 'left', bold: false, fontSize: 0, bg: '' }
}

// 归一化：每行单元格条数补齐到列数；hidden 的 colspan 展开为多条；缺省值补齐
export function normalizeDesign(d) {
  const out = {
    title: d.title || '', subtitle: d.subtitle || '',
    titleSize: d.titleSize || 18, subtitleSize: d.subtitleSize || 16,
    fontSize: d.fontSize || 14, cellPadding: d.cellPadding ?? 9,
    colWidths: (d.colWidths?.length ? d.colWidths : [22, 28, 22, 28]).map(w => Math.max(1, +w || 10)),
    remark: d.remark || '',
    rows: []
  }
  const cols = out.colWidths.length
  for (const row of d.rows || []) {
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
    out.rows.push({ height: row.height || 0, cells: cells.slice(0, cols) })
  }
  if (!out.rows.length) out.rows.push({ height: 44, cells: Array.from({ length: cols }, () => blankCell()) })
  return out
}

export function designFields(design) {
  const names = []
  for (const row of design.rows) for (const c of row.cells) {
    if (c.hidden) continue
    if (c.kind === 'field' && c.field?.trim() && !names.includes(c.field.trim())) names.push(c.field.trim())
    for (const m of String(c.text || '').matchAll(/\{\{\s*([^{}]+?)\s*\}\}/g)) {
      const n = m[1].trim()
      if (n && !names.includes(n)) names.push(n)
    }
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

// 生成 A4 表格 HTML（内联样式，屏幕预览与打印一致）。selected={r,c} 时高亮该单元格（设计器用）。
export function designHtml(design, data = {}, opts = {}) {
  const d = design
  const total = d.colWidths.reduce((a, b) => a + b, 0) || 100
  let html = ''
  if (d.title) html += `<div style="text-align:center;font-size:${d.titleSize}pt;font-weight:700;line-height:1.5">${esc(d.title)}</div>`
  if (d.subtitle) html += `<div style="text-align:center;font-size:${d.subtitleSize}pt;font-weight:700;line-height:1.5;margin-bottom:14px">${esc(d.subtitle)}</div>`
  html += `<table class="design-tab" style="width:100%;border-collapse:collapse;table-layout:fixed;font-size:${d.fontSize}px;line-height:1.7;color:#222">`
  html += '<colgroup>' + d.colWidths.map(w => `<col style="width:${(w / total * 100).toFixed(2)}%">`).join('') + '</colgroup>'
  d.rows.forEach((row, r) => {
    html += '<tr>'
    row.cells.forEach((c, ci) => {
      if (c.hidden) return
      const sel = opts.selected && opts.selected.r === r && opts.selected.c === ci
      const styles = [
        'border:1px solid #666', `padding:${d.cellPadding}px 12px`, 'vertical-align:top',
        'word-break:break-all', `text-align:${c.align || 'left'}`
      ]
      if (row.height) styles.push(`height:${row.height}px`)
      if (c.bg) styles.push(`background:${c.bg}`)
      if (c.bold) styles.push('font-weight:700')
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
      } else if (c.kind === 'sign') {
        content = fillText(c.text || '', data, !opts.forPrint) +
          `<div style="margin-top:34px;text-align:right;color:#999;font-size:12px">签字：　　　　　　日期：　　　　　</div>`
      } else {
        content = fillText(c.text || '', data, !opts.forPrint) || '&nbsp;'
      }
      html += `<td data-r="${r}" data-c="${ci}" colspan="${c.colspan || 1}" rowspan="${c.rowspan || 1}" style="${styles.join(';')}">${content}</td>`
    })
    html += '</tr>'
  })
  html += '</table>'
  if (d.remark) html += `<div style="margin-top:8px;font-size:${Math.max(11, d.fontSize - 1)}px">${esc(d.remark)}</div>`
  return html
}
