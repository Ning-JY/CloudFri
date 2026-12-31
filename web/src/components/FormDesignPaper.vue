<script setup>
import { computed } from 'vue'
import { designHtml } from './formDesign'

const props = defineProps({
  design: { type: Object, required: true },
  data: { type: Object, default: () => ({}) },
  selected: { type: Object, default: null }, // {block,r,c}
  selectedBlock: { type: Number, default: -1 },
  selectable: { type: Boolean, default: false }
})
const emit = defineEmits(['select', 'selectBlock'])
const html = computed(() => designHtml(props.design, props.data,
  { selected: props.selected, selectedBlock: props.selectedBlock, selectable: props.selectable }))
function onClick(e) {
  if (!props.selectable) return
  const td = e.target.closest('td[data-r]')
  if (td) {
    emit('selectBlock', +td.dataset.b)
    emit('select', { block: +td.dataset.b, r: +td.dataset.r, c: +td.dataset.c })
    return
  }
  const blk = e.target.closest('[data-block]')
  if (blk) emit('selectBlock', +blk.dataset.block)
}
</script>

<template>
  <div class="paper design-paper" :class="{ selectable, landscape: design.orientation === 'landscape' }"
    v-html="html" @click="onClick"></div>
</template>

<style scoped>
.design-paper { color: #222; }
.design-paper :deep(.ffe) { color: #b9c2dc; }
.design-paper :deep(.ffv) { color: #1d3fae; font-weight: 600; }
.design-paper.selectable :deep(td) { cursor: pointer; }
.design-paper.selectable :deep(td:hover) { background: rgba(74, 108, 247, .05); }
.design-paper.selectable :deep([data-block]) { cursor: pointer; }
</style>
