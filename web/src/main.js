import { createApp } from 'vue'
import { createPinia } from 'pinia'
import naive from 'naive-ui'
import App from './App.vue'
import router from './router'
import { installModalDrag } from './utils/dragModal'
import './style.css'

installModalDrag()

// 拖文件到页面任意处松手时，阻止浏览器直接打开该文件（拖拽上传区 DropZone 自己会处理 drop）
for (const ev of ['dragover', 'drop']) {
  window.addEventListener(ev, (e) => {
    if ([...(e.dataTransfer?.types || [])].includes('Files')) e.preventDefault()
  })
}

const app = createApp(App)
app.use(createPinia())
app.use(router)
app.use(naive)
app.mount('#app')
