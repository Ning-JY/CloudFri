// 全站弹窗拖拽：按住 n-modal（preset=card）的标题栏即可移动弹窗。
// 一处安装、全站生效，各弹窗组件零改动；弹窗关闭即卸载，重开自动回居中位置。
// 标题栏内的按钮/输入框等交互元素不触发拖拽（关闭按钮照常可点）。
export function installModalDrag() {
  let drag = null

  document.addEventListener('pointerdown', (e) => {
    if (e.button !== undefined && e.button !== 0) return
    const header = e.target.closest?.('.n-modal .n-card-header')
    if (!header) return
    if (e.target.closest('button, input, select, textarea, a, .n-card-header__close, .n-button, .n-input, .n-select')) return
    const card = header.closest('.n-card')
    if (!card) return
    const rect = card.getBoundingClientRect()
    const cur = card._dragOffset || { x: 0, y: 0 }
    drag = {
      card,
      startX: e.clientX, startY: e.clientY,
      baseX: cur.x, baseY: cur.y,
      // 未偏移时卡片的原始位置（当前 rect 含已有偏移，扣掉才是基准）
      originLeft: rect.left - cur.x, originTop: rect.top - cur.y,
      width: rect.width
    }
    header.setPointerCapture?.(e.pointerId)
    e.preventDefault()
  })

  document.addEventListener('pointermove', (e) => {
    if (!drag) return
    let x = drag.baseX + (e.clientX - drag.startX)
    let y = drag.baseY + (e.clientY - drag.startY)
    // 限位：标题栏至少留一截在视口内，拖不丢
    const minX = -(drag.originLeft + drag.width - 120)
    const maxX = window.innerWidth - 120 - drag.originLeft
    const minY = -drag.originTop
    const maxY = window.innerHeight - 48 - drag.originTop
    x = Math.min(maxX, Math.max(minX, x))
    y = Math.min(maxY, Math.max(minY, y))
    drag.card._dragOffset = { x, y }
    drag.card.style.transform = `translate(${x}px, ${y}px)`
  })

  const end = () => { drag = null }
  document.addEventListener('pointerup', end)
  document.addEventListener('pointercancel', end)
}
