// 流程表单计算字段：求和（sum 指定字段）与人民币大写（upper 指定金额字段）。
// 与后端 FormCalc.cs 同口径：前端填写实时计算，后端保存/下载时复算。
const DIGITS = ['零', '壹', '贰', '叁', '肆', '伍', '陆', '柒', '捌', '玖']
const SMALL = ['', '拾', '佰', '仟']
const BIG = ['', '万', '亿', '兆']

function intUpper(n) {
  const digits = String(n)
  let s = '', zeroPending = false
  for (let i = 0; i < digits.length; i++) {
    const pos = digits.length - 1 - i
    const d = digits.charCodeAt(i) - 48
    if (d === 0) {
      if (pos % 4 === 0 && pos > 0) {
        const section = Math.floor(n / Math.pow(10, pos)) % 10000
        if (section > 0) { s += BIG[pos / 4]; zeroPending = false }
        else if (s) zeroPending = true
      } else if (s) zeroPending = true
      continue
    }
    if (zeroPending) { s += '零'; zeroPending = false }
    s += DIGITS[d] + SMALL[pos % 4]
    if (pos % 4 === 0 && pos > 0) s += BIG[pos / 4]
  }
  return s
}
/** 人民币大写：1234.56 -> 壹仟贰佰叁拾肆元伍角陆分；0 -> 零元整。 */
export function upperRmb(amount) {
  const n = Number(amount) || 0
  if (n === 0) return '零元整'
  const cents = Math.round(Math.abs(n) * 100)
  const yuan = Math.floor(cents / 100), jiao = Math.floor(cents / 10) % 10, fen = cents % 10
  let s = n < 0 ? '负' : ''
  if (yuan > 0) s += intUpper(yuan) + '元'
  else if (jiao === 0 && fen === 0) s += '零元'
  if (jiao === 0 && fen === 0) s += '整'
  else {
    if (jiao > 0) s += DIGITS[jiao] + '角'
    else if (yuan > 0 && fen > 0) s += '零'
    s += fen > 0 ? DIGITS[fen] + '分' : '整'
  }
  return s
}

export const numOf = (data, name) => {
  const v = parseFloat(String(data?.[name] ?? '').replace(/[,￥¥\s]/g, ''))
  return isNaN(v) ? 0 : v
}

/** 按字段配置顺序计算 calc 字段，原地写回 data（大写可引用先算出的合计）。 */
export function applyCalc(fields, data) {
  for (const f of fields || []) {
    if (f.type !== 'calc' || !f.calc) continue
    if (f.calc.kind === 'sum') {
      const sum = (f.calc.fields || []).reduce((a, n) => a + numOf(data, n), 0)
      data[f.name] = sum.toFixed(2)
    } else if (f.calc.kind === 'upper') {
      data[f.name] = upperRmb(numOf(data, f.calc.field))
    }
  }
  return data
}

/** 预览/打印时字段值显示：金额类千分位两位小数，其余原样。 */
export function formatFieldValue(field, value) {
  if (value == null || String(value).trim() === '') return ''
  if (field && (field.type === 'number' || field.type === 'calc')
      && /金额|合计|小写/.test(field.name)) {
    const n = parseFloat(String(value).replace(/,/g, ''))
    if (!isNaN(n)) return n.toLocaleString('zh-CN', { minimumFractionDigits: 2, maximumFractionDigits: 2 })
  }
  return String(value)
}
