import { ref } from 'vue'
import { useMessage } from 'naive-ui'

// 全站共用的上传执行器（UploadBtn 点选与 DropZone 拖拽共用同一套逻辑，不要各写一份）：
// 逐个调父页给的 upload(file, onProgress, meta) 上传（meta={index,total} 供批量场景区分单/多文件），
// 暴露 busy/pct/curName 给界面显示进度；全部完成调 onDone(results)，父页刷新列表。
// silent=true 时不弹自带的成功提示（父页要按上传结果给专门提示时用，如 GCFX 回填提示）。
export function useUploadRunner(getUpload, { silent = () => false, onDone } = {}) {
  const message = useMessage()
  const busy = ref(false)
  const pct = ref(0)
  const curName = ref('')

  async function run(files) {
    if (!files.length || busy.value) return
    busy.value = true
    const results = []
    try {
      for (let i = 0; i < files.length; i++) {
        const f = files[i]
        curName.value = files.length > 1 ? `${f.name}（${i + 1}/${files.length}）` : f.name
        pct.value = 0
        results.push(await getUpload()(f, (p) => { pct.value = p }, { index: i, total: files.length }))
      }
      if (results.length && !silent()) message.success(files.length > 1 ? `已上传 ${results.length} 个文件` : '上传成功')
      if (results.length) onDone?.(results)
    } catch (err) {
      message.error(err?.response?.data?.message || err?.message || '上传失败')
      if (results.length) onDone?.(results)
    } finally {
      busy.value = false
      pct.value = 0
      curName.value = ''
    }
  }

  return { busy, pct, curName, run }
}
