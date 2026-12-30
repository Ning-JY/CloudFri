<script setup>
import { NConfigProvider, NMessageProvider, NDialogProvider, zhCN, dateZhCN, darkTheme } from 'naive-ui'
import { useThemeStore } from './stores/theme'

const theme = useThemeStore()
theme.init() // 挂载前先把深色类落到 body，避免首屏闪烁

const themeOverrides = {
  common: {
    primaryColor: '#4a6cf7',
    primaryColorHover: '#6484f8',
    primaryColorPressed: '#3550c8',
    primaryColorSuppl: '#8b7cf6',
    borderRadius: '12px',
    cardColor: 'rgba(255,255,255,.82)',
    modalColor: 'rgba(255,255,255,.88)',
    popoverColor: 'rgba(255,255,255,.9)',
    inputColor: 'rgba(255,255,255,.72)',
    fontFamily: '"PingFang SC","Microsoft YaHei",system-ui,-apple-system,"Segoe UI",sans-serif'
  },
  Card: { borderRadius: '20px' },
  Button: { borderRadiusMedium: '12px' }
}
</script>

<template>
  <NConfigProvider :locale="zhCN" :date-locale="dateZhCN" :theme="theme.dark ? darkTheme : null" :theme-overrides="themeOverrides">
    <NMessageProvider>
      <NDialogProvider>
        <router-view />
      </NDialogProvider>
    </NMessageProvider>
  </NConfigProvider>
</template>
