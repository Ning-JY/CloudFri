<script setup>
import { computed } from 'vue'
import { designHtml } from './formDesign'

const props = defineProps({
  design: { type: Object, required: true },
  data: { type: Object, default: () => ({}) },
  selected: { type: Object, default: null },
  selectable: { type: Boolean, default: false }
})
const emit = defineEmits(['select'])
const html = computed(() => designHtml(props.design, props.data, { selected: props.selected }))
function onClick(e) {
  if (!props.selectable) return
  const td = e.target.closest('td[data-r]')
  if (td) emit('select', { r: +td.dataset.r, c: +td.dataset.c })
}
</script>

<template>
  <div class="paper design-paper" :class="{ selectable }" v-html="html" @click="onClick"></div>
</template>

<style scoped>
.design-paper { color: #222; }
.design-paper :deep(.ffe) { color: #b9c2dc; }
.design-paper :deep(.ffv) { color: #1d3fae; font-weight: 600; }
.design-paper.selectable :deep(td) { cursor: pointer; }
.design-paper.selectable :deep(td:hover) { background: rgba(74, 108, 247, .05); }
</style>
