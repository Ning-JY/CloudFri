<script setup>
import { computed } from 'vue'
import { fmt } from '../utils'

// 开票分摊编辑器（新增开票与编辑开票共用）：一张票关联多个项目，手动填每项目分摊金额，
// 分摊合计须等于整票金额。modelValue: [{ projectId, amount }]；projects: [{id, code, name}]
const props = defineProps({
  modelValue: { type: Array, default: () => [] },
  projects: { type: Array, default: () => [] },
  total: { type: Number, default: null }
})
const emit = defineEmits(['update:modelValue'])
const allocSum = computed(() => props.modelValue.reduce((n, a) => n + (Number(a.amount) || 0), 0))
const diff = computed(() => (props.total || 0) - allocSum.value)
function update(i, patch) {
  const next = props.modelValue.map((a, j) => (j === i ? { ...a, ...patch } : a))
  emit('update:modelValue', next)
}
function addRow() {
  emit('update:modelValue', [...props.modelValue, { projectId: null, amount: diff.value > 0 ? Math.round(diff.value * 100) / 100 : null }])
}
function removeRow(i) {
  emit('update:modelValue', props.modelValue.filter((_, j) => j !== i))
}
</script>

<template>
  <div>
    <div v-for="(a, i) in modelValue" :key="i" style="display:flex;gap:8px;margin-bottom:8px;align-items:center">
      <n-select :value="a.projectId" filterable style="flex:1;min-width:0" placeholder="选择分摊项目"
        :options="projects.map(p => ({ label: p.code + ' · ' + p.name, value: p.id }))"
        @update:value="(v) => update(i, { projectId: v })" />
      <n-input-number :value="a.amount" :min="0" :precision="2" placeholder="分摊金额（元）" style="width:170px"
        @update:value="(v) => update(i, { amount: v })" />
      <n-button size="small" quaternary type="error" :disabled="modelValue.length <= 1" @click="removeRow(i)">删</n-button>
    </div>
    <div style="display:flex;align-items:center;gap:10px">
      <n-button size="small" dashed @click="addRow">+ 添加分摊项目</n-button>
      <span class="small" :style="{ color: Math.abs(diff) < 0.01 ? 'var(--pri)' : '#c0392b' }">
        分摊合计 {{ fmt(allocSum) }} 元{{ Math.abs(diff) < 0.01 ? '，与整票一致' : `，与整票差 ${fmt(diff)} 元` }}
      </span>
    </div>
  </div>
</template>
