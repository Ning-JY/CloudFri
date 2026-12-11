<script setup>
import { ref } from 'vue'
import { useMessage } from 'naive-ui'
import { useUploadRunner } from '../composables/useUploadRunner'

// 拖拽上传区：把文件拖到区域上方整块高亮，松手即上传（与 UploadBtn 点选共用 useUploadRunner，
// 进度/提示/完成回调口径一致）。用法：<DropZone :upload="fn" hint="松开上传到「软件版」" @done="...">区域内容</DropZone>
// multiple=false 时拖入多个文件只取第一个并提示（成果文件每类只保留一份的场景）。
// class 等属性透传到根元素，可直接替代原有容器 div（如 class="ftile" / class="card"）。
const props = defineProps({
  upload: { type: Function, required: true },
  multiple: { type: Boolean, default: false },
  silent: { type: Boolean, default: false },
  disabled: { type: Boolean, default: false },
  hint: { type: String, default: '松开鼠标上传文件' }
})
const emit = defineEmits(['done'])
const message = useMessage()
const { busy, pct, curName, run } = useUploadRunner(() => props.upload, {
  silent: () => props.silent,
  onDone: (results) => emit('done', results)
})

const dragging = ref(false)
let enterCount = 0
const hasFiles = (e) => [...(e.dataTransfer?.types || [])].includes('Files')

function onDragEnter(e) {
  if (props.disabled || busy.value || !hasFiles(e)) return
  e.preventDefault()
  enterCount++
  dragging.value = true
}
function onDragOver(e) {
  if (props.disabled || busy.value || !hasFiles(e)) return
  e.preventDefault()
  e.dataTransfer.dropEffect = 'copy'
}
function onDragLeave(e) {
  if (!hasFiles(e)) return
  enterCount = Math.max(0, enterCount - 1)
  if (!enterCount) dragging.value = false
}
async function onDrop(e) {
  e.preventDefault()
  enterCount = 0
  dragging.value = false
  if (props.disabled || busy.value) return
  // 过滤掉拖入的文件夹（只传文件）
  const items = [...(e.dataTransfer?.items || [])]
  const files = []
  let dirCount = 0
  items.forEach((it, i) => {
    if (it.kind !== 'file') return
    const entry = it.webkitGetAsEntry?.()
    if (entry?.isDirectory) { dirCount++; return }
    const f = e.dataTransfer.files[i] || it.getAsFile()
    if (f) files.push(f)
  })
  if (!files.length && e.dataTransfer?.files?.length) files.push(...e.dataTransfer.files)
  if (dirCount) message.warning(`已忽略 ${dirCount} 个文件夹，请拖入文件`)
  if (!files.length) return
  if (!props.multiple && files.length > 1) {
    message.warning(`该位置只保留一个文件，已取第一个「${files[0].name}」`)
    await run([files[0]])
  } else {
    await run(files)
  }
}
</script>

<template>
  <div class="drop-zone" @dragenter="onDragEnter" @dragover="onDragOver" @dragleave="onDragLeave" @drop="onDrop">
    <slot />
    <div v-if="dragging" class="drop-overlay">
      <svg viewBox="0 0 24 24" width="30" height="30" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4"/><polyline points="17 8 12 3 7 8"/><line x1="12" y1="3" x2="12" y2="15"/></svg>
      <div>{{ hint }}</div>
    </div>
    <div v-if="busy" class="drop-progress">
      <n-progress type="line" :percentage="pct" :height="6" :show-indicator="false" style="width:130px" />
      <span class="small mut num">{{ pct }}%</span>
      <span class="small faint drop-cur">{{ curName }}</span>
    </div>
  </div>
</template>

<style scoped>
.drop-zone { position: relative; }
.drop-overlay {
  position: absolute; inset: 0; z-index: 20; border-radius: inherit;
  border: 2px dashed var(--pri, #186140); background: rgba(24, 97, 64, .08);
  display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 6px;
  color: var(--pri, #186140); font-size: 13.5px; font-weight: 650; pointer-events: none;
  text-align: center; padding: 8px;
}
.drop-progress {
  position: absolute; left: 50%; bottom: 8px; transform: translateX(-50%); z-index: 21;
  display: inline-flex; align-items: center; gap: 7px; max-width: 92%;
  background: var(--card, #fff); border: 1px solid var(--line-soft, #e3e8e4); border-radius: 999px;
  padding: 4px 12px; box-shadow: 0 4px 14px rgba(0, 0, 0, .10); white-space: nowrap;
}
.drop-cur { max-width: 180px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
</style>
