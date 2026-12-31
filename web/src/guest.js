// 访客模式（免登录演示）：开启后所有 /api 请求由本模块的自定义 axios adapter 在浏览器内拦截处理，
// 不发任何网络请求、不加载真实项目/合同/台账数据；访客新增/修改的数据只存内存（刷新或退出即清空），不落库。
// 返回结构逐项对齐后端各 Controller 的 DTO（camelCase），页面代码零改动即可在访客模式下运行。
import { DICT_FALLBACK } from './stores/dicts'

export const GUEST_KEY = 'cloudfri_guest'
export const isGuest = () => sessionStorage.getItem(GUEST_KEY) === '1'

// 与后端种子一致的三张流程模板（SeedData.cs）
const YONGYIN_FIELDS = JSON.stringify([
  { name: '用印事由', type: 'textarea', required: true }, { name: '印章类别', type: 'select', required: true, options: ['公司公章', '合同专用章', '财务专用章', '法人章'] },
  { name: '用印文件份数', type: 'number', required: true }, { name: '申请部门', type: 'text', auto: 'department' },
  { name: '经办人', type: 'text', auto: 'user' }, { name: '文件报送单位', type: 'text', required: true },
  { name: '文件主要内容', type: 'textarea', required: true }
])
const ff = (n) => `<span class="ff" data-f="${n}">{{${n}}}</span>`
// 与后端新版解析一致的预览结构（dpage 页边距/行高/字体），访客演示签名区多行高度不塌
const YONGYIN_PREVIEW = (() => {
  const td = (inner, span = 1, valign = 'middle', align = 'center') =>
    `<td${span > 1 ? ` colspan="${span}"` : ''} style="border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;padding:0pt 5.4pt 0pt 5.4pt;vertical-align:${valign};word-break:break-all;overflow-wrap:anywhere;white-space:normal"><div style="text-align:${align};margin-top:0;margin-bottom:0;line-height:28pt"><span style="font-family:&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif;font-size:16pt">${inner}</span></div></td>`
  const row = (h, cells) => `<tr${h ? ` style="height:${h}pt"` : ''}>${cells}</tr>`
  return `<div class="dpage" data-pv="4" data-pw="595.3" data-ph="841.9" style="padding:85.05pt 76.55pt 73.7pt 76.55pt;box-sizing:border-box">` +
    `<p style="text-align:center;margin-top:0;margin-bottom:0;line-height:28pt"><span style="font-family:&quot;Microsoft YaHei&quot;,&quot;微软雅黑&quot;,sans-serif;font-size:20pt">宜宾规划设计咨询集团有限公司</span></p>` +
    `<p style="text-align:center;margin-top:0;margin-bottom:0;line-height:28pt"><span style="font-family:&quot;Microsoft YaHei&quot;,&quot;微软雅黑&quot;,sans-serif;font-size:22pt">用印申请表</span></p>` +
    `<table class="dtab" style="border-collapse:collapse;table-layout:fixed;width:96.36%">` +
    `<colgroup><col style="width:30.15%"><col style="width:17.2%"><col style="width:10.4%"><col style="width:25.92%"><col style="width:16.33%"></colgroup>` +
    row(45.2, td('用印事由') + td(ff('用印事由'), 4, 'middle', 'justify')) +
    row(48.2, td('印章类别') + td(ff('印章类别'), 2, 'middle', 'justify') + td('用印文件份数') + td(ff('用印文件份数'), 1, 'middle', 'justify')) +
    row(41.35, td('申请部门及经办人') + td(ff('申请部门') + ' ' + ff('经办人'), 4, 'middle', 'justify')) +
    row(48.2, td('文件报送单位') + td(ff('文件报送单位'), 4, 'top', 'justify')) +
    row(87.25, td('文件主要内容') + td(ff('文件主要内容'), 4, 'top', 'justify')) +
    row(0, td('部门负责人意见：', 2, 'middle', 'justify') + td('分管领导意见：', 3, 'middle', 'justify')) +
    row(77.05, td('&nbsp;', 2, 'top') + td('&nbsp;', 3, 'top')) +
    row(0, td('总经理意见：', 2, 'middle', 'justify') + td('董事长意见：', 3, 'middle', 'justify')) +
    row(88.85, td('&nbsp;', 2, 'top') + td('&nbsp;', 3, 'top')) +
    row(0, td('印章保管员存档签字确认：', 2, 'middle', 'justify') + td('&nbsp;', 3)) +
    `</table>` +
    `<p style="text-align:left;margin-top:0;margin-bottom:0;line-height:1.25"><span style="font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:14pt">备注：部门填写初审意见，领导签署审批意见。</span></p></div>`
})()
const YONGYIN_DESIGN = "{\"version\": 2, \"fontSize\": 14, \"blocks\": [{\"type\": \"heading\", \"text\": \"宜宾规划设计咨询集团有限公司\", \"font\": \"微软雅黑\", \"fontSize\": 20, \"bold\": false, \"align\": \"center\", \"marginTop\": 0, \"marginBottom\": 2}, {\"type\": \"heading\", \"text\": \"用印申请表\", \"font\": \"微软雅黑\", \"fontSize\": 22, \"bold\": false, \"align\": \"center\", \"marginTop\": 0, \"marginBottom\": 14}, {\"type\": \"table\", \"colWidths\": [22, 28, 22, 28], \"cellPadding\": 9, \"rows\": [{\"height\": 52, \"cells\": [{\"kind\": \"label\", \"text\": \"用印事由\", \"colspan\": 1, \"rowspan\": 1, \"hidden\": false, \"align\": \"left\", \"bold\": false, \"font\": \"仿宋\", \"fontSize\": 16}, {\"kind\": \"field\", \"text\": \"\", \"field\": \"用印事由\", \"colspan\": 3, \"rowspan\": 1, \"hidden\": false, \"align\": \"left\", \"bold\": false, \"font\": \"仿宋\", \"fontSize\": 16}, {\"kind\": \"blank\", \"text\": \"\", \"colspan\": 1, \"rowspan\": 1, \"hidden\": true}, {\"kind\": \"blank\", \"text\": \"\", \"colspan\": 1, \"rowspan\": 1, \"hidden\": true}]}, {\"height\": 44, \"cells\": [{\"kind\": \"label\", \"text\": \"印章类别\", \"colspan\": 1, \"rowspan\": 1, \"hidden\": false, \"align\": \"left\", \"bold\": false, \"font\": \"仿宋\", \"fontSize\": 16}, {\"kind\": \"field\", \"text\": \"\", \"field\": \"印章类别\", \"colspan\": 1, \"rowspan\": 1, \"hidden\": false, \"align\": \"left\", \"bold\": false, \"font\": \"仿宋\", \"fontSize\": 16}, {\"kind\": \"label\", \"text\": \"用印文件份数\", \"colspan\": 1, \"rowspan\": 1, \"hidden\": false, \"align\": \"left\", \"bold\": false, \"font\": \"仿宋\", \"fontSize\": 16}, {\"kind\": \"field\", \"text\": \"\", \"field\": \"用印文件份数\", \"colspan\": 1, \"rowspan\": 1, \"hidden\": false, \"align\": \"left\", \"bold\": false, \"font\": \"仿宋\", \"fontSize\": 16}]}, {\"height\": 44, \"cells\": [{\"kind\": \"label\", \"text\": \"申请部门\", \"colspan\": 1, \"rowspan\": 1, \"hidden\": false, \"align\": \"left\", \"bold\": false, \"font\": \"仿宋\", \"fontSize\": 16}, {\"kind\": \"field\", \"text\": \"\", \"field\": \"申请部门\", \"colspan\": 1, \"rowspan\": 1, \"hidden\": false, \"align\": \"left\", \"bold\": false, \"font\": \"仿宋\", \"fontSize\": 16}, {\"kind\": \"label\", \"text\": \"经办人\", \"colspan\": 1, \"rowspan\": 1, \"hidden\": false, \"align\": \"left\", \"bold\": false, \"font\": \"仿宋\", \"fontSize\": 16}, {\"kind\": \"field\", \"text\": \"\", \"field\": \"经办人\", \"colspan\": 1, \"rowspan\": 1, \"hidden\": false, \"align\": \"left\", \"bold\": false, \"font\": \"仿宋\", \"fontSize\": 16}]}, {\"height\": 44, \"cells\": [{\"kind\": \"label\", \"text\": \"文件报送单位\", \"colspan\": 1, \"rowspan\": 1, \"hidden\": false, \"align\": \"left\", \"bold\": false, \"font\": \"仿宋\", \"fontSize\": 16}, {\"kind\": \"field\", \"text\": \"\", \"field\": \"文件报送单位\", \"colspan\": 3, \"rowspan\": 1, \"hidden\": false, \"align\": \"left\", \"bold\": false, \"font\": \"仿宋\", \"fontSize\": 16}, {\"kind\": \"blank\", \"text\": \"\", \"colspan\": 1, \"rowspan\": 1, \"hidden\": true}, {\"kind\": \"blank\", \"text\": \"\", \"colspan\": 1, \"rowspan\": 1, \"hidden\": true}]}, {\"height\": 76, \"cells\": [{\"kind\": \"label\", \"text\": \"文件主要内容\", \"colspan\": 1, \"rowspan\": 1, \"hidden\": false, \"align\": \"left\", \"bold\": false, \"font\": \"仿宋\", \"fontSize\": 16}, {\"kind\": \"field\", \"text\": \"\", \"field\": \"文件主要内容\", \"colspan\": 3, \"rowspan\": 1, \"hidden\": false, \"align\": \"left\", \"bold\": false, \"font\": \"仿宋\", \"fontSize\": 16}, {\"kind\": \"blank\", \"text\": \"\", \"colspan\": 1, \"rowspan\": 1, \"hidden\": true}, {\"kind\": \"blank\", \"text\": \"\", \"colspan\": 1, \"rowspan\": 1, \"hidden\": true}]}]}, {\"type\": \"sign\", \"cols\": [{\"label\": \"部门负责人意见：\"}, {\"label\": \"分管领导意见：\"}], \"height\": 110, \"showDate\": true, \"bordered\": true, \"font\": \"仿宋\", \"fontSize\": 16, \"bold\": false}, {\"type\": \"sign\", \"cols\": [{\"label\": \"总经理意见：\"}, {\"label\": \"董事长意见：\"}], \"height\": 110, \"showDate\": true, \"bordered\": true, \"font\": \"仿宋\", \"fontSize\": 16, \"bold\": false}, {\"type\": \"sign\", \"cols\": [{\"label\": \"印章保管员存档签字确认：\"}], \"height\": 84, \"showDate\": true, \"bordered\": true, \"font\": \"仿宋\", \"fontSize\": 16, \"bold\": false}, {\"type\": \"text\", \"text\": \"备注：部门填写初审意见，领导签署审批意见。\", \"font\": \"黑体\", \"fontSize\": 14, \"bold\": false, \"align\": \"left\", \"marginTop\": 8, \"marginBottom\": 0}]}"
// Excel 财务表种子（与后端 SeedData 一致：字段配置 + 后端解析的预览 HTML）
const ZIJIN_FIELDS = "[{\"name\": \"申请部门\", \"type\": \"text\", \"auto\": \"department\"}, {\"name\": \"填表日期\", \"type\": \"date\", \"auto\": \"today\"}, {\"name\": \"摘要1\", \"type\": \"text\"}, {\"name\": \"金额1\", \"type\": \"number\"}, {\"name\": \"摘要2\", \"type\": \"text\"}, {\"name\": \"金额2\", \"type\": \"number\"}, {\"name\": \"摘要3\", \"type\": \"text\"}, {\"name\": \"金额3\", \"type\": \"number\"}, {\"name\": \"摘要4\", \"type\": \"text\"}, {\"name\": \"金额4\", \"type\": \"number\"}, {\"name\": \"摘要5\", \"type\": \"text\"}, {\"name\": \"金额5\", \"type\": \"number\"}, {\"name\": \"合计小写\", \"type\": \"calc\", \"calc\": {\"kind\": \"sum\", \"fields\": [\"金额1\", \"金额2\", \"金额3\", \"金额4\", \"金额5\"]}}, {\"name\": \"合计大写\", \"type\": \"calc\", \"calc\": {\"kind\": \"upper\", \"field\": \"合计小写\"}}, {\"name\": \"备注\", \"type\": \"textarea\"}, {\"name\": \"收款单位\", \"type\": \"text\", \"required\": true}, {\"name\": \"账户\", \"type\": \"text\"}, {\"name\": \"开户银行\", \"type\": \"text\"}, {\"name\": \"经办人\", \"type\": \"text\", \"auto\": \"user\"}]"
const ZIJIN_PREVIEW = "<div class=\"dpage xpage\" data-xpv=\"1\" data-orient=\"portrait\" data-pw=\"595.3\" data-ph=\"841.9\" style=\"padding:54pt 18pt 54pt 18pt;box-sizing:border-box\"><table class=\"dtab xtab\" style=\"border-collapse:collapse;table-layout:fixed;width:100%\"><colgroup><col style=\"width:11.77%\"><col style=\"width:8.86%\"><col style=\"width:15.31%\"><col style=\"width:6.33%\"><col style=\"width:12.36%\"><col style=\"width:13.66%\"><col style=\"width:11.77%\"><col style=\"width:19.95%\"></colgroup><tr style=\"height:24pt\"><td colspan=\"8\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;方正小标宋简体&quot;,&quot;FZXiaoBiaoSong-B05S&quot;,SimSun,serif;font-size:20pt;font-weight:bold;border-top:none;border-bottom:none;border-left:none;border-right:none;text-align:center;vertical-align:middle;padding:1pt 3pt;\">宜宾规划设计咨询集团有限公司</td></tr><tr style=\"height:25.5pt\"><td colspan=\"8\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;方正小标宋简体&quot;,&quot;FZXiaoBiaoSong-B05S&quot;,SimSun,serif;font-size:20pt;font-weight:bold;border-top:none;border-bottom:none;border-left:none;border-right:none;text-align:center;vertical-align:middle;padding:1pt 3pt;\">资金支付通用审批单</td></tr><tr style=\"height:25.5pt\"><td colspan=\"8\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;方正小标宋简体&quot;,&quot;FZXiaoBiaoSong-B05S&quot;,SimSun,serif;font-size:14pt;border-top:none;border-bottom:none;border-left:none;border-right:none;text-align:center;vertical-align:middle;padding:1pt 3pt;\">  □集团本部  □编研院  □智通  □长晟  □产融  □城发  □更新</td></tr><tr style=\"height:24pt\"><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif;font-size:12pt;border-top:none;border-bottom:none;border-left:none;border-right:none;text-align:left;vertical-align:middle;padding:1pt 3pt;\">申请部门：</td><td colspan=\"3\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif;font-size:12pt;border-top:none;border-bottom:none;border-left:none;border-right:none;text-align:justify;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"申请部门\">{{申请部门}}</span></td><td colspan=\"4\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif;font-size:12pt;border-top:none;border-bottom:none;border-left:none;border-right:none;text-align:right;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">填表日期：<span class=\"ff\" data-f=\"填表日期\">{{填表日期}}</span></td></tr><tr style=\"height:19pt\"><td colspan=\"5\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif;font-size:12pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">摘     要（付款事由）</td><td colspan=\"3\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif;font-size:12pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">金     额</td></tr><tr style=\"height:24pt\"><td colspan=\"5\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif;font-size:12pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"摘要1\">{{摘要1}}</span></td><td colspan=\"3\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif;font-size:12pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"金额1\">{{金额1}}</span></td></tr><tr style=\"height:24pt\"><td colspan=\"5\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif;font-size:12pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"摘要2\">{{摘要2}}</span></td><td colspan=\"3\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif;font-size:12pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"金额2\">{{金额2}}</span></td></tr><tr style=\"height:24pt\"><td colspan=\"5\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif;font-size:12pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"摘要3\">{{摘要3}}</span></td><td colspan=\"3\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif;font-size:12pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"金额3\">{{金额3}}</span></td></tr><tr style=\"height:24pt\"><td colspan=\"5\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif;font-size:12pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"摘要4\">{{摘要4}}</span></td><td colspan=\"3\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif;font-size:12pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"金额4\">{{金额4}}</span></td></tr><tr style=\"height:24pt\"><td colspan=\"5\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif;font-size:12pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"摘要5\">{{摘要5}}</span></td><td colspan=\"3\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif;font-size:12pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"金额5\">{{金额5}}</span></td></tr><tr style=\"height:24pt\"><td colspan=\"5\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif;font-size:12pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;padding:1pt 3pt;\">合计（小写）</td><td colspan=\"3\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif;font-size:12pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"合计小写\">{{合计小写}}</span></td></tr><tr style=\"height:24pt\"><td colspan=\"2\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif;font-size:12pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;padding:1pt 3pt;\">合计（大写）</td><td colspan=\"6\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif;font-size:12pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:left;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"合计大写\">{{合计大写}}</span></td></tr><tr style=\"height:30pt\"><td colspan=\"2\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif;font-size:12pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;padding:1pt 3pt;\">备        注</td><td colspan=\"6\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif;font-size:14pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:left;vertical-align:middle;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"备注\">{{备注}}</span></td></tr><tr style=\"height:30pt\"><td colspan=\"2\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif;font-size:12pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;padding:1pt 3pt;\">收款（人）单位名称</td><td colspan=\"6\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif;font-size:12pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"收款单位\">{{收款单位}}</span></td></tr><tr style=\"height:30pt\"><td colspan=\"2\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif;font-size:12pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">账        户</td><td colspan=\"3\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif;font-size:12pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:left;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"账户\">{{账户}}</span></td><td colspan=\"3\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif;font-size:12pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:left;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">开户银行：<span class=\"ff\" data-f=\"开户银行\">{{开户银行}}</span></td></tr><tr style=\"height:36pt\"><td colspan=\"2\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif;font-size:12pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;padding:1pt 3pt;\">经办人</td><td colspan=\"6\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif;font-size:12pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:top;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"经办人\">{{经办人}}</span></td></tr><tr style=\"height:45pt\"><td colspan=\"2\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif;font-size:12pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">部门负责人</td><td colspan=\"6\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif;font-size:12pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:top;white-space:pre-wrap;padding:1pt 3pt;\">&nbsp;</td></tr><tr style=\"height:45pt\"><td colspan=\"2\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif;font-size:12pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">财务管理部</td><td colspan=\"6\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif;font-size:12pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:top;white-space:pre-wrap;padding:1pt 3pt;\">&nbsp;</td></tr><tr style=\"height:60pt\"><td colspan=\"2\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif;font-size:12pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">分管部门领导</td><td colspan=\"6\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif;font-size:12pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:top;white-space:pre-wrap;padding:1pt 3pt;\">&nbsp;</td></tr><tr style=\"height:60pt\"><td colspan=\"2\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif;font-size:12pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;padding:1pt 3pt;\">分管财务领导</td><td colspan=\"6\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif;font-size:12pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:top;white-space:pre-wrap;padding:1pt 3pt;\">&nbsp;</td></tr><tr style=\"height:60pt\"><td colspan=\"2\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif;font-size:12pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;padding:1pt 3pt;\">总经理</td><td colspan=\"6\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif;font-size:12pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:top;white-space:pre-wrap;padding:1pt 3pt;\">&nbsp;</td></tr><tr style=\"height:60pt\"><td colspan=\"2\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif;font-size:12pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;padding:1pt 3pt;\">董事长</td><td colspan=\"6\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif;font-size:12pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:top;white-space:pre-wrap;padding:1pt 3pt;\">&nbsp;</td></tr><tr style=\"height:48pt\"><td colspan=\"8\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif;font-size:12pt;border-top:none;border-bottom:none;border-left:none;border-right:none;text-align:left;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">注：签批权限签批权限：2000元以下签到集团分管财务领导，2000元（含）-20万元以下签到集团总经理，20万<br>         元以上（含）签到集团董事长；</td></tr></table></div>"
const CHAILV_FIELDS = "[{\"name\": \"报销部门\", \"type\": \"text\", \"auto\": \"department\"}, {\"name\": \"报销日期\", \"type\": \"date\", \"auto\": \"today\"}, {\"name\": \"单据张数\", \"type\": \"number\"}, {\"name\": \"出差人\", \"type\": \"text\", \"auto\": \"user\"}, {\"name\": \"出差事由\", \"type\": \"textarea\", \"required\": true}, {\"name\": \"起日1\", \"type\": \"text\"}, {\"name\": \"止日1\", \"type\": \"text\"}, {\"name\": \"出发地1\", \"type\": \"text\"}, {\"name\": \"到达地1\", \"type\": \"text\"}, {\"name\": \"天数1\", \"type\": \"number\"}, {\"name\": \"职别1\", \"type\": \"text\"}, {\"name\": \"人数1\", \"type\": \"number\"}, {\"name\": \"伙食标准1\", \"type\": \"number\"}, {\"name\": \"伙食金额1\", \"type\": \"number\"}, {\"name\": \"公杂标准1\", \"type\": \"number\"}, {\"name\": \"公杂金额1\", \"type\": \"number\"}, {\"name\": \"交通票数1\", \"type\": \"number\"}, {\"name\": \"交通金额1\", \"type\": \"number\"}, {\"name\": \"住宿票数1\", \"type\": \"number\"}, {\"name\": \"住宿金额1\", \"type\": \"number\"}, {\"name\": \"其它票数1\", \"type\": \"number\"}, {\"name\": \"其它金额1\", \"type\": \"number\"}, {\"name\": \"起日2\", \"type\": \"text\"}, {\"name\": \"止日2\", \"type\": \"text\"}, {\"name\": \"出发地2\", \"type\": \"text\"}, {\"name\": \"到达地2\", \"type\": \"text\"}, {\"name\": \"天数2\", \"type\": \"number\"}, {\"name\": \"职别2\", \"type\": \"text\"}, {\"name\": \"人数2\", \"type\": \"number\"}, {\"name\": \"伙食标准2\", \"type\": \"number\"}, {\"name\": \"伙食金额2\", \"type\": \"number\"}, {\"name\": \"公杂标准2\", \"type\": \"number\"}, {\"name\": \"公杂金额2\", \"type\": \"number\"}, {\"name\": \"交通票数2\", \"type\": \"number\"}, {\"name\": \"交通金额2\", \"type\": \"number\"}, {\"name\": \"住宿票数2\", \"type\": \"number\"}, {\"name\": \"住宿金额2\", \"type\": \"number\"}, {\"name\": \"其它票数2\", \"type\": \"number\"}, {\"name\": \"其它金额2\", \"type\": \"number\"}, {\"name\": \"起日3\", \"type\": \"text\"}, {\"name\": \"止日3\", \"type\": \"text\"}, {\"name\": \"出发地3\", \"type\": \"text\"}, {\"name\": \"到达地3\", \"type\": \"text\"}, {\"name\": \"天数3\", \"type\": \"number\"}, {\"name\": \"职别3\", \"type\": \"text\"}, {\"name\": \"人数3\", \"type\": \"number\"}, {\"name\": \"伙食标准3\", \"type\": \"number\"}, {\"name\": \"伙食金额3\", \"type\": \"number\"}, {\"name\": \"公杂标准3\", \"type\": \"number\"}, {\"name\": \"公杂金额3\", \"type\": \"number\"}, {\"name\": \"交通票数3\", \"type\": \"number\"}, {\"name\": \"交通金额3\", \"type\": \"number\"}, {\"name\": \"住宿票数3\", \"type\": \"number\"}, {\"name\": \"住宿金额3\", \"type\": \"number\"}, {\"name\": \"其它票数3\", \"type\": \"number\"}, {\"name\": \"其它金额3\", \"type\": \"number\"}, {\"name\": \"起日4\", \"type\": \"text\"}, {\"name\": \"止日4\", \"type\": \"text\"}, {\"name\": \"出发地4\", \"type\": \"text\"}, {\"name\": \"到达地4\", \"type\": \"text\"}, {\"name\": \"天数4\", \"type\": \"number\"}, {\"name\": \"职别4\", \"type\": \"text\"}, {\"name\": \"人数4\", \"type\": \"number\"}, {\"name\": \"伙食标准4\", \"type\": \"number\"}, {\"name\": \"伙食金额4\", \"type\": \"number\"}, {\"name\": \"公杂标准4\", \"type\": \"number\"}, {\"name\": \"公杂金额4\", \"type\": \"number\"}, {\"name\": \"交通票数4\", \"type\": \"number\"}, {\"name\": \"交通金额4\", \"type\": \"number\"}, {\"name\": \"住宿票数4\", \"type\": \"number\"}, {\"name\": \"住宿金额4\", \"type\": \"number\"}, {\"name\": \"其它票数4\", \"type\": \"number\"}, {\"name\": \"其它金额4\", \"type\": \"number\"}, {\"name\": \"起日5\", \"type\": \"text\"}, {\"name\": \"止日5\", \"type\": \"text\"}, {\"name\": \"出发地5\", \"type\": \"text\"}, {\"name\": \"到达地5\", \"type\": \"text\"}, {\"name\": \"天数5\", \"type\": \"number\"}, {\"name\": \"职别5\", \"type\": \"text\"}, {\"name\": \"人数5\", \"type\": \"number\"}, {\"name\": \"伙食标准5\", \"type\": \"number\"}, {\"name\": \"伙食金额5\", \"type\": \"number\"}, {\"name\": \"公杂标准5\", \"type\": \"number\"}, {\"name\": \"公杂金额5\", \"type\": \"number\"}, {\"name\": \"交通票数5\", \"type\": \"number\"}, {\"name\": \"交通金额5\", \"type\": \"number\"}, {\"name\": \"住宿票数5\", \"type\": \"number\"}, {\"name\": \"住宿金额5\", \"type\": \"number\"}, {\"name\": \"其它票数5\", \"type\": \"number\"}, {\"name\": \"其它金额5\", \"type\": \"number\"}, {\"name\": \"起日6\", \"type\": \"text\"}, {\"name\": \"止日6\", \"type\": \"text\"}, {\"name\": \"出发地6\", \"type\": \"text\"}, {\"name\": \"到达地6\", \"type\": \"text\"}, {\"name\": \"天数6\", \"type\": \"number\"}, {\"name\": \"职别6\", \"type\": \"text\"}, {\"name\": \"人数6\", \"type\": \"number\"}, {\"name\": \"伙食标准6\", \"type\": \"number\"}, {\"name\": \"伙食金额6\", \"type\": \"number\"}, {\"name\": \"公杂标准6\", \"type\": \"number\"}, {\"name\": \"公杂金额6\", \"type\": \"number\"}, {\"name\": \"交通票数6\", \"type\": \"number\"}, {\"name\": \"交通金额6\", \"type\": \"number\"}, {\"name\": \"住宿票数6\", \"type\": \"number\"}, {\"name\": \"住宿金额6\", \"type\": \"number\"}, {\"name\": \"其它票数6\", \"type\": \"number\"}, {\"name\": \"其它金额6\", \"type\": \"number\"}, {\"name\": \"起日7\", \"type\": \"text\"}, {\"name\": \"止日7\", \"type\": \"text\"}, {\"name\": \"出发地7\", \"type\": \"text\"}, {\"name\": \"到达地7\", \"type\": \"text\"}, {\"name\": \"天数7\", \"type\": \"number\"}, {\"name\": \"职别7\", \"type\": \"text\"}, {\"name\": \"人数7\", \"type\": \"number\"}, {\"name\": \"伙食标准7\", \"type\": \"number\"}, {\"name\": \"伙食金额7\", \"type\": \"number\"}, {\"name\": \"公杂标准7\", \"type\": \"number\"}, {\"name\": \"公杂金额7\", \"type\": \"number\"}, {\"name\": \"交通票数7\", \"type\": \"number\"}, {\"name\": \"交通金额7\", \"type\": \"number\"}, {\"name\": \"住宿票数7\", \"type\": \"number\"}, {\"name\": \"住宿金额7\", \"type\": \"number\"}, {\"name\": \"其它票数7\", \"type\": \"number\"}, {\"name\": \"其它金额7\", \"type\": \"number\"}, {\"name\": \"起日8\", \"type\": \"text\"}, {\"name\": \"止日8\", \"type\": \"text\"}, {\"name\": \"出发地8\", \"type\": \"text\"}, {\"name\": \"到达地8\", \"type\": \"text\"}, {\"name\": \"天数8\", \"type\": \"number\"}, {\"name\": \"职别8\", \"type\": \"text\"}, {\"name\": \"人数8\", \"type\": \"number\"}, {\"name\": \"伙食标准8\", \"type\": \"number\"}, {\"name\": \"伙食金额8\", \"type\": \"number\"}, {\"name\": \"公杂标准8\", \"type\": \"number\"}, {\"name\": \"公杂金额8\", \"type\": \"number\"}, {\"name\": \"交通票数8\", \"type\": \"number\"}, {\"name\": \"交通金额8\", \"type\": \"number\"}, {\"name\": \"住宿票数8\", \"type\": \"number\"}, {\"name\": \"住宿金额8\", \"type\": \"number\"}, {\"name\": \"其它票数8\", \"type\": \"number\"}, {\"name\": \"其它金额8\", \"type\": \"number\"}, {\"name\": \"合计小写\", \"type\": \"calc\", \"calc\": {\"kind\": \"sum\", \"fields\": [\"伙食金额1\", \"伙食金额2\", \"伙食金额3\", \"伙食金额4\", \"伙食金额5\", \"伙食金额6\", \"伙食金额7\", \"伙食金额8\", \"公杂金额1\", \"公杂金额2\", \"公杂金额3\", \"公杂金额4\", \"公杂金额5\", \"公杂金额6\", \"公杂金额7\", \"公杂金额8\", \"交通金额1\", \"交通金额2\", \"交通金额3\", \"交通金额4\", \"交通金额5\", \"交通金额6\", \"交通金额7\", \"交通金额8\", \"住宿金额1\", \"住宿金额2\", \"住宿金额3\", \"住宿金额4\", \"住宿金额5\", \"住宿金额6\", \"住宿金额7\", \"住宿金额8\", \"其它金额1\", \"其它金额2\", \"其它金额3\", \"其它金额4\", \"其它金额5\", \"其它金额6\", \"其它金额7\", \"其它金额8\"]}}, {\"name\": \"合计大写\", \"type\": \"calc\", \"calc\": {\"kind\": \"upper\", \"field\": \"合计小写\"}}]"
const CHAILV_PREVIEW = "<div class=\"dpage xpage\" data-xpv=\"1\" data-orient=\"landscape\" data-pw=\"841.9\" data-ph=\"595.3\" style=\"padding:54pt 18pt 54pt 18pt;box-sizing:border-box\"><table class=\"dtab xtab\" style=\"border-collapse:collapse;table-layout:fixed;width:100%\"><colgroup><col style=\"width:7.1%\"><col style=\"width:7.1%\"><col style=\"width:5.72%\"><col style=\"width:5.72%\"><col style=\"width:5.72%\"><col style=\"width:5.72%\"><col style=\"width:5.72%\"><col style=\"width:5.72%\"><col style=\"width:5.72%\"><col style=\"width:5.72%\"><col style=\"width:5.72%\"><col style=\"width:5.72%\"><col style=\"width:5.72%\"><col style=\"width:5.72%\"><col style=\"width:5.72%\"><col style=\"width:5.72%\"><col style=\"width:5.72%\"></colgroup><tr style=\"height:27pt\"><td colspan=\"17\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:22pt;font-weight:bold;text-decoration:underline;border-top:none;border-bottom:none;border-left:none;border-right:none;text-align:center;vertical-align:middle;padding:1pt 3pt;\"> 宜宾规划设计咨询集团有限公司 </td></tr><tr style=\"height:18.75pt\"><td colspan=\"17\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:12pt;border-top:none;border-bottom:none;border-left:none;border-right:none;text-align:center;vertical-align:middle;padding:1pt 3pt;\"> □集团本部     □编研院     □智通     □长晟     □产融     □城发     □更新</td></tr><tr style=\"height:27pt\"><td colspan=\"17\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:22pt;font-weight:bold;text-decoration:underline;border-top:none;border-bottom:none;border-left:none;border-right:none;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">差 旅 费 报 销 单</td></tr><tr style=\"height:15pt\"><td colspan=\"17\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:none;border-bottom:none;border-left:none;border-right:none;text-align:left;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"> 报销部门：<span class=\"ff\" data-f=\"报销部门\">{{报销部门}}</span>          <span class=\"ff\" data-f=\"报销日期\">{{报销日期}}</span>          附单据 <span class=\"ff\" data-f=\"单据张数\">{{单据张数}}</span> 张</td></tr><tr style=\"height:25pt\"><td colspan=\"2\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:1.5pt solid #000;border-bottom:0.5pt solid #000;border-left:1.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">出差人</td><td colspan=\"15\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:1.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"出差人\">{{出差人}}</span></td></tr><tr style=\"height:25pt\"><td colspan=\"2\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:1.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">事  由</td><td colspan=\"15\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"出差事由\">{{出差事由}}</span></td></tr><tr style=\"height:25pt\"><td colspan=\"2\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:1.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">   年</td><td colspan=\"3\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">起止地点及停留时间</td><td colspan=\"2\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">人员情况</td><td colspan=\"2\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">伙食费</td><td colspan=\"2\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">公杂费</td><td colspan=\"2\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">交通费</td><td colspan=\"2\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">住宿费</td><td colspan=\"2\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">其它</td></tr><tr style=\"height:30pt\"><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:1.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">起日</td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">止日</td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">出发地</td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">到达地</td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">天数</td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">职别</td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">人数</td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">标准</td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">报销<br>金额</td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">标准</td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">报销<br>金额</td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">票数</td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">报销<br>金额</td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">票数</td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">报销<br>金额</td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">票数</td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:1.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">报销<br>金额</td></tr><tr style=\"height:21pt\"><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:1.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"起日1\">{{起日1}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"止日1\">{{止日1}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"出发地1\">{{出发地1}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"到达地1\">{{到达地1}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"天数1\">{{天数1}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"职别1\">{{职别1}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"人数1\">{{人数1}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"伙食标准1\">{{伙食标准1}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"伙食金额1\">{{伙食金额1}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"公杂标准1\">{{公杂标准1}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"公杂金额1\">{{公杂金额1}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"交通票数1\">{{交通票数1}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"交通金额1\">{{交通金额1}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"住宿票数1\">{{住宿票数1}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"住宿金额1\">{{住宿金额1}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"其它票数1\">{{其它票数1}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:1.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"其它金额1\">{{其它金额1}}</span></td></tr><tr style=\"height:21pt\"><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:1.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"起日2\">{{起日2}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"止日2\">{{止日2}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"出发地2\">{{出发地2}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"到达地2\">{{到达地2}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"天数2\">{{天数2}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"职别2\">{{职别2}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"人数2\">{{人数2}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"伙食标准2\">{{伙食标准2}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"伙食金额2\">{{伙食金额2}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"公杂标准2\">{{公杂标准2}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"公杂金额2\">{{公杂金额2}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"交通票数2\">{{交通票数2}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"交通金额2\">{{交通金额2}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"住宿票数2\">{{住宿票数2}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"住宿金额2\">{{住宿金额2}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"其它票数2\">{{其它票数2}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:1.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"其它金额2\">{{其它金额2}}</span></td></tr><tr style=\"height:21pt\"><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:1.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"起日3\">{{起日3}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"止日3\">{{止日3}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"出发地3\">{{出发地3}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"到达地3\">{{到达地3}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"天数3\">{{天数3}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"职别3\">{{职别3}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"人数3\">{{人数3}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"伙食标准3\">{{伙食标准3}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"伙食金额3\">{{伙食金额3}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"公杂标准3\">{{公杂标准3}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"公杂金额3\">{{公杂金额3}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"交通票数3\">{{交通票数3}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"交通金额3\">{{交通金额3}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"住宿票数3\">{{住宿票数3}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"住宿金额3\">{{住宿金额3}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"其它票数3\">{{其它票数3}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:1.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"其它金额3\">{{其它金额3}}</span></td></tr><tr style=\"height:21pt\"><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:1.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"起日4\">{{起日4}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"止日4\">{{止日4}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"出发地4\">{{出发地4}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"到达地4\">{{到达地4}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"天数4\">{{天数4}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"职别4\">{{职别4}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"人数4\">{{人数4}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"伙食标准4\">{{伙食标准4}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"伙食金额4\">{{伙食金额4}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"公杂标准4\">{{公杂标准4}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"公杂金额4\">{{公杂金额4}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"交通票数4\">{{交通票数4}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"交通金额4\">{{交通金额4}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"住宿票数4\">{{住宿票数4}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"住宿金额4\">{{住宿金额4}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"其它票数4\">{{其它票数4}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:1.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"其它金额4\">{{其它金额4}}</span></td></tr><tr style=\"height:21pt\"><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:1.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"起日5\">{{起日5}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"止日5\">{{止日5}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"出发地5\">{{出发地5}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"到达地5\">{{到达地5}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"天数5\">{{天数5}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"职别5\">{{职别5}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"人数5\">{{人数5}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"伙食标准5\">{{伙食标准5}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"伙食金额5\">{{伙食金额5}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"公杂标准5\">{{公杂标准5}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"公杂金额5\">{{公杂金额5}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"交通票数5\">{{交通票数5}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"交通金额5\">{{交通金额5}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"住宿票数5\">{{住宿票数5}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"住宿金额5\">{{住宿金额5}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"其它票数5\">{{其它票数5}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:1.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"其它金额5\">{{其它金额5}}</span></td></tr><tr style=\"height:21pt\"><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:1.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"起日6\">{{起日6}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"止日6\">{{止日6}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"出发地6\">{{出发地6}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"到达地6\">{{到达地6}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"天数6\">{{天数6}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"职别6\">{{职别6}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"人数6\">{{人数6}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"伙食标准6\">{{伙食标准6}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"伙食金额6\">{{伙食金额6}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"公杂标准6\">{{公杂标准6}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"公杂金额6\">{{公杂金额6}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"交通票数6\">{{交通票数6}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"交通金额6\">{{交通金额6}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"住宿票数6\">{{住宿票数6}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"住宿金额6\">{{住宿金额6}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"其它票数6\">{{其它票数6}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:1.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"其它金额6\">{{其它金额6}}</span></td></tr><tr style=\"height:21pt\"><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:1.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"起日7\">{{起日7}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"止日7\">{{止日7}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"出发地7\">{{出发地7}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"到达地7\">{{到达地7}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"天数7\">{{天数7}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"职别7\">{{职别7}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"人数7\">{{人数7}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"伙食标准7\">{{伙食标准7}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"伙食金额7\">{{伙食金额7}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"公杂标准7\">{{公杂标准7}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"公杂金额7\">{{公杂金额7}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"交通票数7\">{{交通票数7}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"交通金额7\">{{交通金额7}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"住宿票数7\">{{住宿票数7}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"住宿金额7\">{{住宿金额7}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"其它票数7\">{{其它票数7}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:1.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"其它金额7\">{{其它金额7}}</span></td></tr><tr style=\"height:21pt\"><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:1.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"起日8\">{{起日8}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"止日8\">{{止日8}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"出发地8\">{{出发地8}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"到达地8\">{{到达地8}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"天数8\">{{天数8}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"职别8\">{{职别8}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"人数8\">{{人数8}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"伙食标准8\">{{伙食标准8}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"伙食金额8\">{{伙食金额8}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"公杂标准8\">{{公杂标准8}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"公杂金额8\">{{公杂金额8}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"交通票数8\">{{交通票数8}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"交通金额8\">{{交通金额8}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"住宿票数8\">{{住宿票数8}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"住宿金额8\">{{住宿金额8}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"其它票数8\">{{其它票数8}}</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:1.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"其它金额8\">{{其它金额8}}</span></td></tr><tr style=\"height:20pt\"><td colspan=\"7\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:1.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">小      计</td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">&nbsp;</td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ffsum\" data-fields=\"伙食金额1,伙食金额2,伙食金额3,伙食金额4,伙食金额5,伙食金额6,伙食金额7,伙食金额8\">0.00</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">&nbsp;</td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ffsum\" data-fields=\"公杂金额1,公杂金额2,公杂金额3,公杂金额4,公杂金额5,公杂金额6,公杂金额7,公杂金额8\">0.00</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">&nbsp;</td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ffsum\" data-fields=\"交通金额1,交通金额2,交通金额3,交通金额4,交通金额5,交通金额6,交通金额7,交通金额8\">0.00</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">&nbsp;</td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ffsum\" data-fields=\"住宿金额1,住宿金额2,住宿金额3,住宿金额4,住宿金额5,住宿金额6,住宿金额7,住宿金额8\">0.00</span></td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">&nbsp;</td><td style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:1.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ffsum\" data-fields=\"其它金额1,其它金额2,其它金额3,其它金额4,其它金额5,其它金额6,其它金额7,其它金额8\">0.00</span></td></tr><tr style=\"height:25pt\"><td colspan=\"17\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:1.5pt solid #000;border-right:0.5pt solid #000;text-align:justify;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">金额合计（大写）：<span class=\"ff\" data-f=\"合计大写\">{{合计大写}}</span>    （小写）<span class=\"ff\" data-f=\"合计小写\">{{合计小写}}</span> 元</td></tr><tr style=\"height:77pt\"><td colspan=\"3\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:12pt;border-top:0.5pt solid #000;border-bottom:1.5pt solid #000;border-left:1.5pt solid #000;border-right:0.5pt solid #000;text-align:left;vertical-align:top;white-space:pre-wrap;padding:1pt 3pt;\">总经理：</td><td colspan=\"3\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:12pt;border-top:0.5pt solid #000;border-bottom:1.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:left;vertical-align:top;white-space:pre-wrap;padding:1pt 3pt;\">分管财务领导：</td><td colspan=\"3\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:12pt;border-top:0.5pt solid #000;border-bottom:1.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:left;vertical-align:top;white-space:pre-wrap;padding:1pt 3pt;\">分管部门领导：</td><td colspan=\"3\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:12pt;border-top:0.5pt solid #000;border-bottom:1.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:left;vertical-align:top;white-space:pre-wrap;padding:1pt 3pt;\">财务管理部：</td><td colspan=\"3\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:12pt;border-top:0.5pt solid #000;border-bottom:1.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:left;vertical-align:top;white-space:pre-wrap;padding:1pt 3pt;\">部门负责人：</td><td colspan=\"2\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:12pt;border-top:0.5pt solid #000;border-bottom:1.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:left;vertical-align:top;white-space:pre-wrap;padding:1pt 3pt;\">经办人：</td></tr></table></div>"
const KAIPIAO_FIELDS = "[{\"name\": \"申请部门\", \"type\": \"text\", \"auto\": \"department\"}, {\"name\": \"申请日期\", \"type\": \"date\", \"auto\": \"today\"}, {\"name\": \"发票种类\", \"type\": \"select\", \"required\": true, \"options\": [\"增值税专用发票\", \"增值税普通发票\"]}, {\"name\": \"甲方单位\", \"type\": \"text\", \"required\": true}, {\"name\": \"纳税人识别号\", \"type\": \"text\"}, {\"name\": \"项目名称\", \"type\": \"text\", \"required\": true}, {\"name\": \"合同金额\", \"type\": \"number\", \"required\": true}, {\"name\": \"合同金额大写\", \"type\": \"calc\", \"calc\": {\"kind\": \"upper\", \"field\": \"合同金额\"}}, {\"name\": \"合同编号\", \"type\": \"text\"}, {\"name\": \"累计已开票金额\", \"type\": \"number\"}, {\"name\": \"本次开票金额\", \"type\": \"number\", \"required\": true}, {\"name\": \"备注\", \"type\": \"textarea\"}]"
const KAIPIAO_PREVIEW = "<div class=\"dpage xpage\" data-xpv=\"1\" data-orient=\"portrait\" data-pw=\"595.3\" data-ph=\"841.9\" style=\"padding:54pt 50.4pt 54pt 50.4pt;box-sizing:border-box\"><table class=\"dtab xtab\" style=\"border-collapse:collapse;table-layout:fixed;width:100%\"><colgroup><col style=\"width:9.28%\"><col style=\"width:9.28%\"><col style=\"width:10.58%\"><col style=\"width:8.26%\"><col style=\"width:20.87%\"><col style=\"width:20.87%\"><col style=\"width:20.87%\"></colgroup><tr style=\"height:32pt\"><td style=\"padding:1pt 3pt;\">&nbsp;</td><td style=\"padding:1pt 3pt;\">&nbsp;</td><td colspan=\"5\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:20pt;font-weight:bold;border-top:none;border-bottom:none;border-left:none;border-right:none;text-align:center;vertical-align:top;padding:1pt 3pt;\">宜宾规划设计咨询集团有限公司</td></tr><tr style=\"height:32pt\"><td style=\"padding:1pt 3pt;\">&nbsp;</td><td style=\"padding:1pt 3pt;\">&nbsp;</td><td colspan=\"5\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:18pt;font-weight:bold;border-top:none;border-bottom:none;border-left:none;border-right:none;text-align:center;vertical-align:middle;padding:1pt 3pt;\">开票申请单</td></tr><tr style=\"height:22pt\"><td colspan=\"7\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:14pt;border-top:none;border-bottom:none;border-left:none;border-right:none;text-align:center;vertical-align:top;white-space:pre-wrap;padding:1pt 3pt;\">     □集团本部  □编研院  □智通  □长晟  □产融  □城发  □更新</td></tr><tr style=\"height:21pt\"><td style=\"padding:1pt 3pt;\">&nbsp;</td><td colspan=\"6\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:12pt;border-top:none;border-bottom:none;border-left:none;border-right:none;text-align:left;vertical-align:top;padding:1pt 3pt;\">申请部门：<span class=\"ff\" data-f=\"申请部门\">{{申请部门}}</span>                    申请日期：<span class=\"ff\" data-f=\"申请日期\">{{申请日期}}</span></td></tr><tr style=\"height:44pt\"><td style=\"padding:1pt 3pt;\">&nbsp;</td><td colspan=\"2\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:10.5pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">申请开具发票的种类</td><td colspan=\"4\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:10.5pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"发票种类\">{{发票种类}}</span></td></tr><tr style=\"height:44pt\"><td style=\"padding:1pt 3pt;\">&nbsp;</td><td colspan=\"2\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:10.5pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">甲方单位名称</td><td colspan=\"4\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:10.5pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"甲方单位\">{{甲方单位}}</span></td></tr><tr style=\"height:44pt\"><td style=\"padding:1pt 3pt;\">&nbsp;</td><td colspan=\"2\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:10.5pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">纳税人识别号</td><td colspan=\"4\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;Calibri&quot;,&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:10.5pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"纳税人识别号\">{{纳税人识别号}}</span></td></tr><tr style=\"height:44pt\"><td style=\"padding:1pt 3pt;\">&nbsp;</td><td colspan=\"2\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:10.5pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">项目名称/类型</td><td colspan=\"4\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;Calibri&quot;,&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:10.5pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"项目名称\">{{项目名称}}</span></td></tr><tr style=\"height:44pt\"><td style=\"padding:1pt 3pt;\">&nbsp;</td><td colspan=\"2\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:10.5pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">合同金额</td><td colspan=\"4\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:10.5pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:left;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">小写：<span class=\"ff\" data-f=\"合同金额\">{{合同金额}}</span>    大写：（<span class=\"ff\" data-f=\"合同金额大写\">{{合同金额大写}}</span>）</td></tr><tr style=\"height:44pt\"><td style=\"padding:1pt 3pt;\">&nbsp;</td><td colspan=\"2\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:10.5pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">合同编号</td><td colspan=\"4\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;Calibri&quot;,&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:10.5pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"合同编号\">{{合同编号}}</span></td></tr><tr style=\"height:44pt\"><td style=\"padding:1pt 3pt;\">&nbsp;</td><td colspan=\"2\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:10.5pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">累计已开票金额 （含本次）</td><td colspan=\"4\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;Calibri&quot;,&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:10.5pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"累计已开票金额\">{{累计已开票金额}}</span></td></tr><tr style=\"height:44pt\"><td style=\"padding:1pt 3pt;\">&nbsp;</td><td colspan=\"2\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:10.5pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">本次开票金额</td><td colspan=\"4\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;Calibri&quot;,&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:10.5pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"本次开票金额\">{{本次开票金额}}</span></td></tr><tr style=\"height:35pt\"><td style=\"padding:1pt 3pt;\">&nbsp;</td><td colspan=\"2\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:10.5pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">备注</td><td colspan=\"4\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;Calibri&quot;,&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:10.5pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\"><span class=\"ff\" data-f=\"备注\">{{备注}}</span></td></tr><tr style=\"height:70pt\"><td style=\"padding:1pt 3pt;\">&nbsp;</td><td rowspan=\"2\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:11pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">审    批    流    程</td><td colspan=\"2\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:10.5pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">经办人</td><td colspan=\"3\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:10.5pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:top;white-space:pre-wrap;padding:1pt 3pt;\">            签字：            日期：</td></tr><tr style=\"height:94pt\"><td style=\"padding:1pt 3pt;\">&nbsp;</td><td colspan=\"2\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:10.5pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:middle;white-space:pre-wrap;padding:1pt 3pt;\">部门负责人</td><td colspan=\"3\" style=\"word-break:break-all;overflow-wrap:anywhere;white-space:normal;font-family:&quot;SimSun&quot;,&quot;宋体&quot;,serif;font-size:10.5pt;border-top:0.5pt solid #000;border-bottom:0.5pt solid #000;border-left:0.5pt solid #000;border-right:0.5pt solid #000;text-align:center;vertical-align:top;white-space:pre-wrap;padding:1pt 3pt;\">            签字：            日期：</td></tr></table></div>"
// Excel 预览 HTML -> 在线设计结构（访客演示复制为在线设计用，与后端 XlsxTemplate.ToDesignJson 同口径）
function previewToDesign(html) {
  const doc = new DOMParser().parseFromString(html || '', 'text/html')
  const page = doc.querySelector('.dpage')
  const table = doc.querySelector('table')
  if (!table) return YONGYIN_DESIGN
  const colWidths = [...table.querySelectorAll('col')].map(c => parseFloat(c.style.width) || 10)
  const cols = colWidths.length || 1
  const rows = []
  const occupied = new Set() // 纵向合并覆盖的格子 "r,c"（预览 HTML 里没有这些 td）
  ;[...table.querySelectorAll('tr')].forEach((tr, r) => {
    const cells = Array.from({ length: cols }, () =>
      ({ kind: 'blank', text: '', colspan: 1, rowspan: 1, hidden: true }))
    let ci = 0
    for (const td of tr.querySelectorAll('td')) {
      while (ci < cols && occupied.has(r + ',' + ci)) ci++
      if (ci >= cols) break
      const cs = td.colSpan || 1, rs = td.rowSpan || 1
      const st = td.style
      const famRaw = (st.fontFamily || '').split(',')[0].replace(/["']/g, '').trim()
      const fam = { SimSun: '宋体', SimHei: '黑体', FangSong: '仿宋', KaiTi: '楷体',
        'Microsoft YaHei': '微软雅黑' }[famRaw] || famRaw
      const cell = { kind: 'blank', text: '', colspan: cs, rowspan: rs, hidden: false,
        align: st.textAlign || 'left',
        valign: st.verticalAlign === 'middle' ? 'center' : st.verticalAlign === 'bottom' ? 'bottom' : 'top',
        bold: st.fontWeight === 'bold' || +st.fontWeight >= 600, italic: st.fontStyle === 'italic',
        font: fam, fontSize: st.fontSize ? Math.round(parseFloat(st.fontSize) * 4 / 3 * 10) / 10 : 0,
        bg: st.backgroundColor && st.backgroundColor !== 'transparent' ? st.backgroundColor : '',
        borders: { top: st.borderTop || 'none', right: st.borderRight || 'none',
          bottom: st.borderBottom || 'none', left: st.borderLeft || 'none' } }
      const sum = td.querySelector('.ffsum')
      const ffs = [...td.querySelectorAll('.ff')]
      if (sum) { cell.kind = 'label'; cell.sumFields = (sum.dataset.fields || '').split(',').filter(Boolean) }
      else if (ffs.length) {
        cell.kind = 'field'; cell.field = ffs[0].dataset.f
        const txt = td.textContent.trim()
        cell.text = ffs.length === 1 && txt === `{{${cell.field}}}` ? '' : txt
      } else if (td.textContent.trim()) { cell.kind = 'label'; cell.text = td.textContent.replace(/\u00a0/g, '').trim() }
      cells[ci] = cell
      for (let rr = r; rr < r + rs; rr++)
        for (let cc = ci; cc < ci + cs; cc++)
          if (rr !== r || cc !== ci) occupied.add(rr + ',' + cc)
      ci += cs
    }
    rows.push({ height: tr.style.height ? Math.round(parseFloat(tr.style.height) * 4 / 3) : 0, cells })
  })
  return JSON.stringify({ version: 2, fontSize: 14,
    orientation: page?.dataset.orient === 'landscape' ? 'landscape' : 'portrait',
    blocks: [{ type: 'table', colWidths, cellPadding: 2, cellPaddingX: 4, rows }] })
}
let formTemplates = null
const FORM_TEMPLATES_SEED = [
  { id: 4, key: 'yongyin', name: '用印申请表', code: 'YY', desc: 'Word 模板：在线填写、预览打印，意见栏打印后手签。', kind: 'docx', version: 1, versionId: 1, isActive: true, schemaJson: '{}', fieldsJson: YONGYIN_FIELDS, previewHtml: YONGYIN_PREVIEW },
  { id: 5, key: 'yongyin-design', name: '用印申请表（在线设计版）', code: 'YY', desc: '在线设计版：版式在系统里设计、所见即所得，意见栏打印后手签。', kind: 'design', version: 1, versionId: 2, isActive: true, schemaJson: '{}', fieldsJson: YONGYIN_FIELDS, previewHtml: '', designJson: YONGYIN_DESIGN },
  { id: 6, key: 'zijin-zhifu', name: '资金支付通用审批单', code: 'ZF', desc: 'Excel 模板：摘要/金额明细自动合计并生成大写，审批签字栏打印后手签。', kind: 'xlsx', version: 1, versionId: 3, isActive: true, schemaJson: '{}', fieldsJson: ZIJIN_FIELDS, previewHtml: ZIJIN_PREVIEW },
  { id: 7, key: 'chailv-baoxiao', name: '差旅费报销单', code: 'CL', desc: 'Excel 模板（横向）：差旅明细 8 行，金额自动合计并生成大写，签字栏打印后手签。', kind: 'xlsx', version: 1, versionId: 4, isActive: true, schemaJson: '{}', fieldsJson: CHAILV_FIELDS, previewHtml: CHAILV_PREVIEW },
  { id: 8, key: 'kaipiao', name: '开票申请单', code: 'KP', desc: 'Excel 模板：合同金额大写自动生成，审批流程签字栏打印后手签。', kind: 'xlsx', version: 1, versionId: 5, isActive: true, schemaJson: '{}', fieldsJson: KAIPIAO_FIELDS, previewHtml: KAIPIAO_PREVIEW },
  { id: 1, kind: 'schema', isActive: true, key: 'seal', name: '盖章申请表', code: 'YZ', desc: '对外报送、合同文件等用印申请，审批意见栏打印后手签。', schemaJson: '{"byKey":"applicant","fields":[{"k":"dept","lb":"申请部门","ph":"如：造价咨询一部"},{"k":"applicant","lb":"申请人","ph":"姓名"},{"k":"reason","lb":"用印事由","ph":"说明用印事由","w":2},{"k":"sealType","lb":"印章类别","type":"sel","opts":["公司公章","合同专用章","财务专用章","法人章"]},{"k":"copies","lb":"用印文件份数","ph":"如：3 份"},{"k":"docName","lb":"用印文件名称","ph":"文件名称","w":2},{"k":"sendTo","lb":"文件报送单位","ph":"报送单位"},{"k":"date","lb":"申请日期","type":"date"}],"opinions":["部门负责人意见","分管领导意见","总经理意见","印章保管员存档确认"]}' },
  { id: 2, kind: 'schema', isActive: true, key: 'expense', name: '费用报销单', code: 'BX', desc: '差旅、办公、招待等费用报销，含费用类别、票据张数与收款方式。', schemaJson: '{"byKey":"person","fields":[{"k":"person","lb":"报销人","ph":"姓名"},{"k":"dept","lb":"所属部门","ph":"如：造价咨询二部"},{"k":"reason","lb":"报销事由","ph":"说明报销事由","w":2},{"k":"cat","lb":"费用类别","type":"sel","opts":["差旅费","办公费","业务招待费","交通费","其他"]},{"k":"amount","lb":"报销金额（元）","ph":"0.00"},{"k":"bills","lb":"票据张数","ph":"如：5 张"},{"k":"payway","lb":"收款方式","type":"sel","opts":["银行转账","现金","冲抵借款"]},{"k":"date","lb":"报销日期","type":"date"}],"opinions":["部门负责人意见","财务审核意见","总经理意见"]}' },
  { id: 3, kind: 'schema', isActive: true, key: 'leave', name: '请假申请表', code: 'QJ', desc: '事假、病假、年休假、调休等请假申请。', schemaJson: '{"byKey":"name","fields":[{"k":"name","lb":"申请人","ph":"姓名"},{"k":"dept","lb":"所属部门","ph":"部门"},{"k":"kind","lb":"请假类别","type":"sel","opts":["事假","病假","年休假","调休","其他"]},{"k":"days","lb":"请假天数","ph":"如：2 天"},{"k":"range","lb":"请假时间","ph":"如：10月28日—10月29日","w":2},{"k":"reason","lb":"请假事由","ph":"说明事由","w":2},{"k":"date","lb":"申请日期","type":"date"}],"opinions":["部门负责人意见","分管领导意见"]}' }
]

let seq = 1000
const nid = () => ++seq
const nowIso = () => new Date().toISOString()
const today = () => new Date().toISOString().slice(0, 10)

let db = null
const FORM_TEMPLATES = () => formTemplates
export function resetGuestDb() {
  seq = 1000
  formTemplates = JSON.parse(JSON.stringify(FORM_TEMPLATES_SEED))
  db = {
    displayName: '访客',
    departments: [
      { id: 3, name: '宜宾项目策划咨询有限公司', sort: 0, isActive: true, parentId: null, level: 1, parentName: null },
      { id: 1, name: '工程咨询事业部', sort: 1, isActive: true, parentId: 3, level: 2, parentName: '宜宾项目策划咨询有限公司' },
      { id: 2, name: '协作人员', sort: 2, isActive: true, parentId: 3, level: 2, parentName: '宜宾项目策划咨询有限公司' }
    ],
    members: [
      { id: 1, name: '演示负责人', gender: 'M', title: '部门负责人', phone: '', departmentIds: [1, 2], primaryDepartmentId: 1, departments: [{ id: 1, name: '工程咨询事业部', isActive: true, isPrimary: true }, { id: 2, name: '协作人员', isActive: true, isPrimary: false }], department: '工程咨询事业部', remark: '', avatarPath: null, isActive: true, sort: 1 },
      { id: 2, name: '演示成员甲', gender: 'F', title: '造价工程师', phone: '', departmentIds: [1], primaryDepartmentId: 1, departments: [{ id: 1, name: '工程咨询事业部', isActive: true, isPrimary: true }], department: '工程咨询事业部', remark: '', avatarPath: null, isActive: true, sort: 2 },
      { id: 3, name: '演示成员乙', gender: 'M', title: null, phone: '', departmentIds: [2], primaryDepartmentId: 2, departments: [{ id: 2, name: '协作人员', isActive: true, isPrimary: true }], department: '协作人员', remark: '', avatarPath: null, isActive: true, sort: 3 }
    ],
    dicts: Object.entries(DICT_FALLBACK).flatMap(([group, names]) => names.map((name, i) => ({ id: nid(), group, name, sort: i + 1, isActive: true }))),
    projects: [],       // { ..., team: [{memberId, role, duty, share}] }
    contracts: [],
    links: [],          // { projectId, contractId, isPrimary }
    receipts: [],       // { id, projectId, contractId, date, amount, method, handler, note, invoiceNo, isReceived, receivedDate }
    files: [],          // 成果文件 { id, projectId, setId, category, fileName, sizeBytes, uploadedBy, uploadedAt, version }
    sets: [],           // { id, projectId, version, isFinal, createdAt }
    docs: [],           // { id, projectId, category, fileName, sizeBytes, uploadedBy, uploadedAt }
    contractFiles: [],  // { id, contractId, fileName, sizeBytes, uploadedBy, uploadedAt }
    library: [],        // { id, name, category, format, sizeBytes, uploadedBy, uploadedAt, isPinned, description }
    records: [],        // 流程表单记录
    bids: [],           // 投标台账
    bidFiles: [],       // 投标文件 { id, bidId, category, fileName, sizeBytes, uploadedBy, uploadedAt }
    certs: [],          // 成员证件 { id, memberId, category, name, certNo, issueDate, expiryDate, remark, fileName, sizeBytes, uploadedBy, createdAt }
    blobs: new Map()    // 文件内容（内存）：key = kind:id，下载/预览时原样返回
  }
}

const memberOf = (id) => db.members.find(m => m.id === id)
const projectOf = (id) => db.projects.find(p => p.id === id)
const contractOf = (id) => db.contracts.find(c => c.id === id)
const sum = (arr, f) => arr.reduce((a, x) => a + (f(x) || 0), 0)
// 分页：与后端分页接口同形——按 params.page/pageSize 切片（getAll 传超大 pageSize 即全量）
const pageOf = (rows, params) => {
  const page = Math.max(1, +(params?.page || 1))
  const size = Math.max(1, +(params?.pageSize || 15))
  return rows.slice((page - 1) * size, page * size)
}

function respond(config, data, status = 200) {
  return Promise.resolve({ data, status, statusText: 'OK', headers: {}, config })
}
function fail(config, status, message) {
  const err = new Error(message)
  err.config = config
  err.response = { status, statusText: '', headers: {}, config, data: { message } }
  return Promise.reject(err)
}
const notFound = (config, what = '记录') => fail(config, 404, what + '不存在')

// ---------- 各域的读模型（对齐后端投影） ----------
function projectListRow(p) {
  const recs = db.receipts.filter(r => r.projectId === p.id)
  return {
    id: p.id, code: p.code, name: p.name, client: p.client, bizType: p.bizType, professionalType: p.professionalType ?? null, status: p.status,
    ownerMemberId: p.ownerMemberId, acceptedDate: p.acceptedDate, submitAmount: p.submitAmount,
    approvedAmount: p.approvedAmount, fee: p.fee, createdBy: p.createdBy, createdAt: p.createdAt,
    received: sum(recs.filter(r => r.isReceived), r => r.amount),
    invoiced: sum(recs, r => r.amount),
    ownerName: p.ownerMemberId ? (memberOf(p.ownerMemberId)?.name ?? null) : null
  }
}
function projectDetail(p) {
  const team = (p.team || []).map((t, i) => {
    const m = memberOf(t.memberId)
    return { id: i + 1, memberId: t.memberId, name: m?.name ?? '', gender: m?.gender ?? 'M', avatarPath: m?.avatarPath ?? null, role: t.role, duty: t.duty, share: t.share }
  })
  const seals = (p.seals || []).map((s, i) => {
    const m = s.memberId ? memberOf(s.memberId) : null
    return { id: i + 1, memberId: s.memberId ?? null, personName: s.personName ?? null, name: m?.name ?? s.personName, gender: m?.gender ?? null, avatarPath: m?.avatarPath ?? null, sealType: s.sealType, role: s.role }
  })
  const contracts = db.links.filter(l => l.projectId === p.id).map(l => {
    const c = contractOf(l.contractId)
    if (!c) return null
    return {
      id: c.id, no: c.no, name: c.name, type: c.type, partyA: c.partyA, amount: c.amount, amountNote: c.amountNote,
      signDate: c.signDate, status: c.status, isPrimary: l.isPrimary,
      files: db.contractFiles.filter(f => f.contractId === c.id).map(f => ({ id: f.id, fileName: f.fileName, sizeBytes: f.sizeBytes, uploadedAt: f.uploadedAt }))
    }
  }).filter(Boolean)
  const receipts = db.receipts.filter(r => allocsOf(r).some(a => a.projectId === p.id)).map(r => {
    const c = r.contractId ? contractOf(r.contractId) : null
    return { id: r.id, date: r.date, amount: r.amount, method: r.method, handler: r.handler, note: r.note, contractId: r.contractId, invoiceNo: r.invoiceNo, issuer: r.issuer ?? null, invoiceFileName: r.invoiceFileName ?? null, isReceived: r.isReceived, receivedDate: r.receivedDate, contractNo: c?.no ?? null, contractName: c?.name ?? null,
      allocAmount: allocsOf(r).find(a => a.projectId === p.id)?.amount ?? null,
      allocations: allocsOf(r).map(a => { const ap = projectOf(a.projectId); return { projectId: a.projectId, projectCode: ap?.code ?? '', projectName: ap?.name ?? '', amount: a.amount } }) }
  })
  const files = db.files.filter(f => f.projectId === p.id)
  return {
    project: {
      id: p.id, code: p.code, name: p.name, client: p.client, contactName: p.contactName, contactPhone: p.contactPhone,
      bizType: p.bizType, professionalType: p.professionalType ?? null, scale: p.scale, status: p.status, ownerMemberId: p.ownerMemberId,
      ownerName: p.ownerMemberId ? (memberOf(p.ownerMemberId)?.name ?? null) : null,
      acceptedDate: p.acceptedDate, dueDate: p.dueDate, reportDate: p.reportDate, reportNo: p.reportNo, archiveNo: p.archiveNo ?? null,
      submitAmount: p.submitAmount, approvedAmount: p.approvedAmount, reviewSubmitAmount: p.reviewSubmitAmount ?? null,
      fee: p.fee, description: p.description, createdAt: p.createdAt, updatedAt: p.updatedAt, createdBy: p.createdBy
    },
    team, seals, contracts, receipts,
    receivedTotal: sum(receipts.filter(r => r.isReceived), r => r.allocAmount ?? 0),
    invoicedTotal: sum(receipts, r => r.allocAmount ?? 0),
    files,
    deliverableSets: db.sets.filter(s => s.projectId === p.id).map(s => ({ id: s.id, version: s.version, isFinal: s.isFinal, createdAt: s.createdAt })),
    docs: db.docs.filter(d => d.projectId === p.id),
    gcfxParses: []
  }
}
function contractListRow(c) {
  const links = db.links.filter(l => l.contractId === c.id)
  return {
    id: c.id, no: c.no, name: c.name, type: c.type, partyA: c.partyA, amount: c.amount, amountNote: c.amountNote,
    signDate: c.signDate, status: c.status, createdBy: c.createdBy, createdAt: c.createdAt,
    fileCount: db.contractFiles.filter(f => f.contractId === c.id).length,
    projectCount: links.length,
    projects: links.map(l => projectOf(l.projectId)?.name).filter(Boolean)
  }
}
const allocsOf = (r) => Array.isArray(r.allocations) ? r.allocations : [{ projectId: r.projectId, amount: r.amount }]
const allocSumFor = (pid, contractId, receivedOnly) => sum(db.receipts.filter(r =>
  (contractId === undefined || (r.contractId ?? null) === contractId) && (!receivedOnly || r.isReceived)),
  r => sum(allocsOf(r).filter(a => a.projectId === pid), a => a.amount ?? 0))
function feesReceiptRow(r) {
  const p = projectOf(r.projectId)
  const c = r.contractId ? contractOf(r.contractId) : null
  return {
    id: r.id, date: r.date, amount: r.amount, method: r.method, handler: r.handler, note: r.note,
    invoiceNo: r.invoiceNo, issuer: r.issuer ?? null, invoiceFileName: r.invoiceFileName ?? null, isReceived: r.isReceived, receivedDate: r.receivedDate,
    projectId: r.projectId, projectCode: p?.code ?? '', projectName: p?.name ?? '',
    contractId: r.contractId, contractNo: c?.no ?? null, contractName: c?.name ?? null,
    allocations: allocsOf(r).map(a => { const ap = projectOf(a.projectId); return { projectId: a.projectId, projectCode: ap?.code ?? '', projectName: ap?.name ?? '', amount: a.amount } })
  }
}
function dashboard() {
  const projects = db.projects
  const receipts = db.receipts
  const feeTotal = sum(projects, p => p.fee)
  const receivedTotal = sum(receipts.filter(r => r.isReceived), r => r.amount)
  const byStatusMap = {}
  projects.forEach(p => { byStatusMap[p.status] = (byStatusMap[p.status] || 0) + 1 })
  const byTypeMap = {}
  projects.forEach(p => { const t = byTypeMap[p.bizType] ||= { type: p.bizType, count: 0, fee: 0 }; t.count++; t.fee += p.fee || 0 })
  const monthly = []
  const base = new Date(); base.setDate(1)
  for (let i = 0; i < 6; i++) {
    const d = new Date(base.getFullYear(), base.getMonth() - (5 - i), 1)
    const ym = `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}`
    monthly.push({
      month: ym,
      newProjects: projects.filter(p => p.acceptedDate && p.acceptedDate.startsWith(ym)).length,
      received: sum(receipts.filter(r => r.isReceived && (r.receivedDate || r.date || '').startsWith(ym)), r => r.amount)
    })
  }
  const receivedByProject = {}
  receipts.filter(r => r.isReceived).forEach(r => { receivedByProject[r.projectId] = (receivedByProject[r.projectId] || 0) + r.amount })
  return {
    kpi: {
      projectTotal: projects.length,
      inProgress: projects.filter(p => p.status === '编制中' || p.status === '审核中').length,
      reported: projects.filter(p => p.status === '已出报告').length,
      feeTotal, receivedTotal, invoicedTotal: sum(receipts, r => r.amount), unreceived: feeTotal - receivedTotal
    },
    byStatus: Object.entries(byStatusMap).map(([status, count]) => ({ status, count })),
    byType: Object.values(byTypeMap),
    monthly,
    byMember: db.members.filter(m => m.isActive).map(m => ({
      id: m.id, name: m.name,
      projectCount: projects.filter(p => p.ownerMemberId === m.id).length,
      fee: sum(projects.filter(p => p.ownerMemberId === m.id), p => p.fee)
    })).sort((a, b) => b.projectCount - a.projectCount),
    recent: [...projects].sort((a, b) => (b.acceptedDate || '').localeCompare(a.acceptedDate || '')).slice(0, 8)
      .map(p => ({ id: p.id, code: p.code, name: p.name, bizType: p.bizType, status: p.status, acceptedDate: p.acceptedDate })),
    pending: projects.filter(p => p.status === '编制中' || p.status === '审核中').slice(0, 8)
      .map(p => ({ id: p.id, code: p.code, name: p.name, status: p.status, acceptedDate: p.acceptedDate })),
    receivedByProject
  }
}

// ---------- adapter ----------
export function guestAdapter(config) {
  if (!db) resetGuestDb()
  const method = (config.method || 'get').toLowerCase()
  let path = (config.url || '').replace(/^\/api/, '')
  const params = { ...(config.params || {}) }
  const qi = path.indexOf('?')
  if (qi >= 0) {
    new URLSearchParams(path.slice(qi + 1)).forEach((v, k) => { params[k] = v })
    path = path.slice(0, qi)
  }
  if (!path.startsWith('/')) path = '/' + path
  let body = config.data
  if (typeof body === 'string') { try { body = JSON.parse(body) } catch { body = {} } }
  const isForm = typeof FormData !== 'undefined' && body instanceof FormData
  if (isForm && config.onUploadProgress) {
    try { config.onUploadProgress({ loaded: 1, total: 1 }) } catch { /* 进度回调失败不阻塞 */ }
  }
  const J = (data, status) => respond(config, data, status)
  const M = (re) => path.match(re)
  let m

  // ===== 账号 =====
  if (path === '/auth/profile' && method === 'get') {
    return J({ id: 0, userName: 'guest', displayName: db.displayName, role: 'Member', roles: ['访客'], roleIds: [], permissions: [], isSuperAdmin: false, memberId: null, createdAt: nowIso(), lastLoginAt: nowIso(), lastLoginIp: '—', member: null })
  }
  if (path === '/auth/profile' && method === 'put') {
    if (body?.displayName) db.displayName = body.displayName
    return J({ id: 0, userName: 'guest', displayName: db.displayName, role: 'Member', roles: ['访客'], roleIds: [], permissions: [], isSuperAdmin: false, memberId: null, createdAt: nowIso(), lastLoginAt: nowIso(), lastLoginIp: '—', member: null })
  }
  if (path === '/auth/change-password') return fail(config, 400, '访客模式下不能修改密码')
  if (path === '/reportgen/templates' && method === 'get') return J([{ id: 'cost-audit', name: '造价审核报告', category: '造价' }])
  if (path === '/reportgen/generate') return fail(config, 400, '访客模式下不支持导出 Word（报告渲染在服务器进行）；导入、映射与预览可正常使用')
  if (path === '/auth/login') return fail(config, 400, '当前为访客模式，请先退出访客模式再登录')

  // ===== 字典 / 成员 / 账号（设置页访客进不去，这里兜底保证不报错） =====
  if (path === '/dicts' && method === 'get') return J(db.dicts)
  if (path === '/dicts' && method === 'post') { const d = { id: nid(), group: body.group, name: body.name, sort: body.sort ?? 99, isActive: true }; db.dicts.push(d); return J({ id: d.id }) }
  if ((m = M(/^\/dicts\/(\d+)$/)) && method === 'put') { const d = db.dicts.find(x => x.id === +m[1]); if (d) Object.assign(d, { name: body.name, sort: body.sort }); return J({ id: +m[1] }) }
  if ((m = M(/^\/dicts\/(\d+)$/)) && method === 'delete') { db.dicts = db.dicts.filter(x => x.id !== +m[1]); return J({ id: +m[1] }) }
  if (path === '/dicts/reorder' && method === 'post') return J({ ok: true })
  if (path === '/departments' && method === 'get') {
    const all = params.includeInactive === 'true' || params.includeInactive === true
    const rows = [...db.departments].filter(d => all || d.isActive).sort((a, b) => a.sort - b.sort)
      .map(d => ({ ...d, memberCount: db.members.filter(x => x.isActive && (x.departments || []).some(dd => dd.id === d.id)).length }))
    return J(rows)
  }
  if (path === '/departments' && method === 'post') { const parent = db.departments.find(x => x.id === body.parentId); const d = { id: nid(), name: body.name, sort: body.sort ?? 99, isActive: true, parentId: body.parentId ?? null, level: body.parentId ? 2 : 1, parentName: parent?.name ?? null }; db.departments.push(d); return J({ id: d.id }) }
  if ((m = M(/^\/departments\/(\d+)$/)) && method === 'put') { const d = db.departments.find(x => x.id === +m[1]); if (d) { const parent = db.departments.find(x => x.id === body.parentId); Object.assign(d, { name: body.name, sort: body.sort, parentId: body.parentId ?? null, level: body.parentId ? 2 : 1, parentName: parent?.name ?? null }) } return J({ id: +m[1] }) }
  if ((m = M(/^\/departments\/(\d+)\/toggle-active$/)) && method === 'post') { const d = db.departments.find(x => x.id === +m[1]); if (d) d.isActive = !d.isActive; return J({ id: +m[1], isActive: d ? d.isActive : true }) }
  // 成员部门形状：按 departmentIds/primaryDepartmentId 重算 departments 明细与主部门名（与后端投影一致）
  const shapeDepts = (mm) => {
    const ids = mm.departmentIds || []
    const primary = ids.includes(mm.primaryDepartmentId) ? mm.primaryDepartmentId : (ids[0] ?? null)
    mm.primaryDepartmentId = primary
    mm.departments = ids.map(id => db.departments.find(d => d.id === id)).filter(Boolean)
      .map(d => ({ id: d.id, name: d.name, isActive: d.isActive, isPrimary: d.id === primary, parentId: d.parentId ?? null, parentName: d.parentName ?? null }))
      .sort((a, b) => (b.isPrimary - a.isPrimary))
    mm.department = mm.departments.find(d => d.isPrimary)?.name || null
    return mm
  }
  if (path === '/members' && method === 'get') {
    const rows = params.includeInactive === 'true' || params.includeInactive === true ? db.members : db.members.filter(x => x.isActive)
    return J([...rows].sort((a, b) => a.sort - b.sort))
  }
  if (path === '/members' && method === 'post') { const mm = shapeDepts({ id: nid(), isActive: true, sort: db.members.length + 1, avatarPath: null, ...body }); db.members.push(mm); return J({ id: mm.id }) }
  if ((m = M(/^\/members\/(\d+)$/)) && method === 'get') {
    const mm = memberOf(+m[1]); if (!mm) return notFound(config, '人员')
    return J({ ...mm, title: mm.title ?? null, createdAt: mm.createdAt || nowIso(), account: null })
  }
  if ((m = M(/^\/members\/(\d+)$/)) && method === 'put') { const mm = memberOf(+m[1]); if (mm) { Object.assign(mm, body); shapeDepts(mm) } return J({ id: +m[1] }) }
  if ((m = M(/^\/members\/(\d+)\/toggle-active$/)) && method === 'post') { const mm = memberOf(+m[1]); if (mm) mm.isActive = !mm.isActive; return J({ id: +m[1] }) }
  // ===== 成员证件档案（访客模拟：文件存 blob，口径与后端一致） =====
  if (path === '/members/cert-summary' && method === 'get') {
    const t = today(), limit = new Date(Date.now() + 90 * 86400000).toISOString().slice(0, 10)
    const byMember = {}
    for (const c of db.certs) {
      const s = byMember[c.memberId] ??= { memberId: c.memberId, total: 0, expired: 0, expiring: 0 }
      s.total++
      if (c.expiryDate && c.expiryDate < t) s.expired++
      else if (c.expiryDate && c.expiryDate <= limit) s.expiring++
    }
    return J(Object.values(byMember))
  }
  if ((m = M(/^\/members\/(\d+)\/certs$/)) && method === 'get') {
    const rows = db.certs.filter(c => c.memberId === +m[1])
      .sort((a, b) => ((a.expiryDate == null) - (b.expiryDate == null)) || String(a.expiryDate || '').localeCompare(String(b.expiryDate || '')) || a.id - b.id)
    return J(rows)
  }
  if ((m = M(/^\/members\/(\d+)\/certs$/)) && method === 'post') {
    const c = { id: nid(), memberId: +m[1], category: body.category, name: body.name, certNo: body.certNo ?? null, issueDate: body.issueDate ?? null, expiryDate: body.expiryDate ?? null, remark: body.remark ?? null, fileName: null, sizeBytes: null, uploadedBy: '访客', createdAt: nowIso() }
    db.certs.push(c); return J({ id: c.id })
  }
  if ((m = M(/^\/members\/(\d+)\/certs\/(\d+)$/)) && method === 'put') {
    const c = db.certs.find(x => x.id === +m[2] && x.memberId === +m[1]); if (!c) return notFound(config, '证件')
    Object.assign(c, { category: body.category, name: body.name, certNo: body.certNo ?? null, issueDate: body.issueDate ?? null, expiryDate: body.expiryDate ?? null, remark: body.remark ?? null })
    return J({ id: c.id })
  }
  if ((m = M(/^\/members\/(\d+)\/certs\/(\d+)$/)) && method === 'delete') {
    db.certs = db.certs.filter(x => x.id !== +m[2]); db.blobs.delete('cert:' + m[2]); return J({ id: +m[2] })
  }
  if ((m = M(/^\/members\/(\d+)\/certs\/(\d+)\/file$/)) && method === 'post') {
    const c = db.certs.find(x => x.id === +m[2] && x.memberId === +m[1]); if (!c) return notFound(config, '证件')
    const file = body.get('file')
    c.fileName = file.name; c.sizeBytes = file.size
    db.blobs.set('cert:' + c.id, file)
    return J({ id: c.id, fileName: c.fileName })
  }
  if ((m = M(/^\/members\/(\d+)\/certs\/(\d+)\/file\/download$/)) && method === 'get') {
    const b = db.blobs.get('cert:' + m[2]); return b ? J(b) : notFound(config, '证件文件')
  }
  if ((m = M(/^\/members\/(\d+)\/certs\/(\d+)\/file$/)) && method === 'delete') {
    const c = db.certs.find(x => x.id === +m[2] && x.memberId === +m[1]); if (!c) return notFound(config, '证件')
    c.fileName = null; c.sizeBytes = null; db.blobs.delete('cert:' + c.id); return J({ id: c.id })
  }
  if (path === '/users' && method === 'get') return J([{ id: 0, userName: 'guest', displayName: db.displayName, role: 'Member', roles: ['访客'], roleIds: [], memberId: null, isActive: true, createdAt: nowIso(), lastLoginAt: nowIso(), lastLoginIp: '—' }])
  if (path.startsWith('/users')) return J({ id: 0 })
  if (path === '/roles' && method === 'get') return J([])
  if (path.startsWith('/roles')) return J({ id: 0 })
  // 菜单表（访客演示菜单，与种子一致并按访客权限过滤：无成员管理/基础设置）
  if (path === '/menus/tree' && method === 'get') return J([
    { id: 1, name: '工作', icon: null, sort: 1, type: '目录', children: [
      { id: 11, parentId: 1, name: '工作台', path: '/', icon: 'home', sort: 1, visible: true, permission: null, type: '菜单' },
      { id: 12, parentId: 1, name: '项目台账', path: '/projects', icon: 'list', sort: 2, visible: true, permission: 'project:view', type: '菜单' },
      { id: 13, parentId: 1, name: '合同台账', path: '/contracts', icon: 'contract', sort: 3, visible: true, permission: 'contract:view', type: '菜单' },
      { id: 14, parentId: 1, name: '投标台账', path: '/bids', icon: 'target', sort: 4, visible: true, permission: 'bid:view', type: '菜单' },
      { id: 15, parentId: 1, name: '收费台账', path: '/fees', icon: 'fee', sort: 5, visible: true, permission: 'fee:view', type: '菜单' }
    ] },
    { id: 2, name: '办公', icon: null, sort: 2, type: '目录', children: [
      { id: 21, parentId: 2, name: '流程模板', path: '/forms', icon: 'form', sort: 1, visible: true, permission: 'form:view', type: '菜单' },
      { id: 22, parentId: 2, name: '资料库', path: '/library', icon: 'library', sort: 2, visible: true, permission: 'library:view', type: '菜单' },
      { id: 24, parentId: 2, name: '报告生成', path: '/report-gen', icon: 'report', sort: 4, visible: true, permission: 'report:generate', type: '菜单' }
    ] },
    { id: 3, name: '分析', icon: null, sort: 3, type: '目录', children: [
      { id: 31, parentId: 3, name: '统计分析', path: '/stats', icon: 'stats', sort: 1, visible: true, permission: 'stats:view', type: '菜单' },
      { id: 32, parentId: 3, name: '收费测算', path: '/fee-calc', icon: 'calc', sort: 2, visible: true, permission: 'feecalc:use', type: '菜单' }
    ] }
  ])
  if (path.startsWith('/menus')) return J([])

  // ===== 工作台 / 统计 =====
  if (path === '/stats/dashboard' && method === 'get') return J(dashboard())

  // ===== 项目 =====
  if (path === '/projects' && method === 'get') {
    let rows = db.projects.map(projectListRow)
    if (params.q) { const q = String(params.q); rows = rows.filter(r => r.name.includes(q) || r.client.includes(q) || r.code.includes(q)) }
    if (params.status) rows = rows.filter(r => r.status === params.status)
    if (params.bizType) rows = rows.filter(r => r.bizType === params.bizType)
    if (params.professionalType) rows = rows.filter(r => r.professionalType === params.professionalType)
    if (params.ownerId) rows = rows.filter(r => r.ownerMemberId === +params.ownerId)
    if (params.year) rows = rows.filter(r => r.acceptedDate && r.acceptedDate.startsWith(String(params.year)))
    rows.sort((a, b) => (b.acceptedDate || '').localeCompare(a.acceptedDate || '') || b.id - a.id)
    // 合计按筛选全量（造价口径与后端/前端 priceOf 一致）
    const price = (r) => (r.bizType === '结算审核' || r.bizType === '预算评审') ? (r.approvedAmount ?? r.submitAmount ?? 0) : (r.submitAmount ?? 0)
    const sums = { count: rows.length, price: sum(rows, price), fee: sum(rows, r => r.fee || 0), received: sum(rows, r => r.received || 0) }
    return J({ rows: pageOf(rows, params), total: rows.length, sums })
  }
  if (path === '/projects' && method === 'post') {
    if (body.reportNo?.trim() && db.projects.some(x => x.reportNo === body.reportNo.trim()))
      return fail(config, 400, `报告编号「${body.reportNo.trim()}」已被其他项目使用，不能重复`)
    const year = (body.acceptedDate || today()).slice(0, 4)
    const count = db.projects.filter(p => p.code.startsWith(`ZJ-${year}-`)).length
    const p = {
      id: nid(), code: `ZJ-${year}-${String(count + 1).padStart(3, '0')}`,
      name: body.name, client: body.client, contactName: body.contactName ?? null, contactPhone: body.contactPhone ?? null,
      bizType: body.bizType, professionalType: body.professionalType ?? null, scale: body.scale ?? null, status: body.status, ownerMemberId: body.ownerMemberId ?? null,
      acceptedDate: body.acceptedDate ?? null, dueDate: body.dueDate ?? null, reportDate: body.reportDate ?? null,
      reportNo: body.reportNo?.trim() || null, archiveNo: body.archiveNo?.trim() || null,
      submitAmount: body.submitAmount ?? null, approvedAmount: body.approvedAmount ?? null, reviewSubmitAmount: body.reviewSubmitAmount ?? null,
      fee: body.fee ?? 0, description: body.description ?? null,
      createdBy: '访客', createdAt: nowIso(), updatedAt: nowIso(),
      team: body.ownerMemberId ? [{ memberId: body.ownerMemberId, role: '项目负责人', duty: '整体项目管理', share: 100 }] : []
    }
    db.projects.push(p)
    return J({ id: p.id, code: p.code })
  }
  if ((m = M(/^\/projects\/(\d+)$/)) && method === 'get') {
    const p = projectOf(+m[1]); return p ? J(projectDetail(p)) : notFound(config, '项目')
  }
  if ((m = M(/^\/projects\/(\d+)$/)) && method === 'put') {
    const p = projectOf(+m[1]); if (!p) return notFound(config, '项目')
    if (body.reportNo?.trim() && db.projects.some(x => x.id !== p.id && x.reportNo === body.reportNo.trim()))
      return fail(config, 400, `报告编号「${body.reportNo.trim()}」已被其他项目使用，不能重复`)
    Object.assign(p, {
      name: body.name, client: body.client, contactName: body.contactName ?? null, contactPhone: body.contactPhone ?? null,
      bizType: body.bizType, professionalType: body.professionalType ?? null, scale: body.scale ?? null, status: body.status, ownerMemberId: body.ownerMemberId ?? null,
      acceptedDate: body.acceptedDate ?? null, dueDate: body.dueDate ?? null, reportDate: body.reportDate ?? null,
      reportNo: body.reportNo?.trim() || null, archiveNo: body.archiveNo?.trim() || null,
      submitAmount: body.submitAmount ?? null, approvedAmount: body.approvedAmount ?? null, reviewSubmitAmount: body.reviewSubmitAmount ?? null,
      fee: body.fee ?? 0, description: body.description ?? null, updatedAt: nowIso()
    })
    return J({ id: p.id })
  }
  if ((m = M(/^\/projects\/(\d+)\/report-no$/)) && method === 'post') {
    const p = projectOf(+m[1]); if (!p) return notFound(config, '项目')
    const prefix = `ZJ-${(p.reportDate || today()).slice(0, 4)}-`
    const seqs = db.projects.map(x => x.reportNo).filter(no => no && no.startsWith(prefix))
      .map(no => parseInt(no.slice(prefix.length), 10)).filter(n => !Number.isNaN(n))
    p.reportNo = prefix + String((seqs.length ? Math.max(...seqs) : 0) + 1).padStart(3, '0')
    p.updatedAt = nowIso()
    return J({ reportNo: p.reportNo })
  }
  if ((m = M(/^\/projects\/(\d+)$/)) && method === 'delete') {
    const pid = +m[1]
    db.projects = db.projects.filter(p => p.id !== pid)
    db.receipts = db.receipts.filter(r => r.projectId !== pid)
    db.links = db.links.filter(l => l.projectId !== pid)
    db.files = db.files.filter(f => f.projectId !== pid)
    db.sets = db.sets.filter(s => s.projectId !== pid)
    db.docs = db.docs.filter(d => d.projectId !== pid)
    return J({ id: pid })
  }
  if ((m = M(/^\/projects\/(\d+)\/team$/)) && method === 'put') {
    const p = projectOf(+m[1]); if (!p) return notFound(config, '项目')
    p.team = (body || []).map(it => ({ memberId: it.memberId, role: it.role, duty: it.duty ?? null, share: it.share }))
    return J({ count: p.team.length })
  }
  if ((m = M(/^\/projects\/(\d+)\/seals$/)) && method === 'put') {
    const p = projectOf(+m[1]); if (!p) return notFound(config, '项目')
    p.seals = (body || [])
      .map(it => ({ memberId: it.memberId ?? null, personName: it.memberId ? null : (it.personName?.trim() || null), sealType: it.sealType, role: it.role }))
      .filter(s => s.memberId || s.personName)
    return J({ count: p.seals.length })
  }

  // ===== 收款（开票/确认收款/编辑/删除） =====
  if ((m = M(/^\/projects\/(\d+)\/receipts$/)) && method === 'post') {
    if (!body.contractId) return fail(config, 400, '请选择所属合同（不选合同不能开票）')
    const r = { id: nid(), projectId: body.allocations?.[0]?.projectId ?? +m[1], contractId: body.contractId, date: body.date, amount: body.amount, method: body.method ?? null, handler: body.handler ?? null, note: body.note ?? null, invoiceNo: body.invoiceNo ?? null, issuer: body.issuer ?? null, allocations: body.allocations ?? [], isReceived: false, receivedDate: null }
    db.receipts.push(r)
    return J({ id: r.id })
  }
  if ((m = M(/^\/projects\/(\d+)\/receipts\/(\d+)$/)) && method === 'put') {
    const r = db.receipts.find(x => x.id === +m[2]); if (!r) return notFound(config, '收款记录')
    if (!body.contractId) return fail(config, 400, '请选择所属合同（不选合同不能开票）')
    Object.assign(r, { date: body.date, amount: body.amount, method: body.method ?? null, handler: body.handler ?? null, note: body.note ?? null, contractId: body.contractId, invoiceNo: body.invoiceNo ?? null, issuer: body.issuer ?? null, allocations: body.allocations ?? [], projectId: body.allocations?.[0]?.projectId ?? r.projectId, isReceived: !!body.isReceived, receivedDate: body.isReceived ? (body.receivedDate ?? r.receivedDate ?? today()) : null })
    return J({ id: r.id })
  }
  if ((m = M(/^\/projects\/(\d+)\/receipts\/(\d+)\/confirm$/)) && method === 'post') {
    const r = db.receipts.find(x => x.id === +m[2]); if (!r) return notFound(config, '收款记录')
    r.isReceived = true; r.receivedDate = body?.receivedDate ?? today()
    return J({ id: r.id, isReceived: true, receivedDate: r.receivedDate })
  }
  if ((m = M(/^\/projects\/(\d+)\/receipts\/(\d+)$/)) && method === 'delete') {
    db.receipts = db.receipts.filter(x => x.id !== +m[2])
    return J({ id: +m[2] })
  }

  // ===== 发票文件（访客模拟：存 blob，刷新即失，与其他文件一致） =====
  if ((m = M(/^\/projects\/(\d+)\/receipts\/(\d+)\/invoice$/)) && method === 'post') {
    const r = db.receipts.find(x => x.id === +m[2] && x.projectId === +m[1]); if (!r) return notFound(config, '收款记录')
    const file = body.get('file')
    r.invoiceFileName = file.name
    db.blobs.set('invoice:' + r.id, file)
    return J({ id: r.id, invoiceFileName: r.invoiceFileName })
  }
  if ((m = M(/^\/projects\/(\d+)\/receipts\/(\d+)\/invoice\/download$/)) && method === 'get') {
    const b = db.blobs.get('invoice:' + m[2]); return b ? J(b) : notFound(config, '发票文件')
  }
  if ((m = M(/^\/projects\/(\d+)\/receipts\/(\d+)\/invoice$/)) && method === 'delete') {
    const r = db.receipts.find(x => x.id === +m[2] && x.projectId === +m[1]); if (!r) return notFound(config, '收款记录')
    r.invoiceFileName = null
    db.blobs.delete('invoice:' + r.id)
    return J({ id: r.id })
  }

  // ===== 成果文件 / 项目资料 =====
  const ensureSet = (pid) => {
    let s = [...db.sets.filter(x => x.projectId === pid)].sort((a, b) => b.version - a.version)[0]
    if (!s) { s = { id: nid(), projectId: pid, version: 1, isFinal: false, createdAt: nowIso() }; db.sets.push(s) }
    return s
  }
  if ((m = M(/^\/projects\/(\d+)\/files\/deliverables$/)) && method === 'post') {
    const file = body.get('file'); const category = body.get('category')
    const set = ensureSet(+m[1])
    const ver = Math.max(0, ...db.files.filter(f => f.projectId === +m[1] && f.category === category && f.setId === set.id).map(f => f.version)) + 1
    const f = { id: nid(), projectId: +m[1], setId: set.id, category, fileName: file.name, sizeBytes: file.size, uploadedBy: '访客', uploadedAt: nowIso(), version: ver }
    db.files.push(f); db.blobs.set('deliverable:' + f.id, file)
    return J({ id: f.id })
  }
  if ((m = M(/^\/projects\/(\d+)\/files\/new-version$/)) && method === 'post') {
    const cur = ensureSet(+m[1])
    if (!db.files.some(f => f.projectId === +m[1] && f.setId === cur.id)) return J({ version: cur.version, created: false })
    db.sets.forEach(s => { if (s.projectId === +m[1]) s.isFinal = false })
    const next = { id: nid(), projectId: +m[1], version: cur.version + 1, isFinal: false, createdAt: nowIso() }
    db.sets.push(next)
    return J({ version: next.version, created: true })
  }
  if ((m = M(/^\/projects\/(\d+)\/files\/sets\/(\d+)\/set-final$/)) && method === 'post') {
    db.sets.forEach(s => { if (s.projectId === +m[1]) s.isFinal = s.id === +m[2] })
    return J({ id: +m[2] })
  }
  if ((m = M(/^\/projects\/(\d+)\/files\/deliverables\/(\d+)$/)) && method === 'delete') {
    db.files = db.files.filter(f => f.id !== +m[2]); db.blobs.delete('deliverable:' + m[2])
    return J({ id: +m[2] })
  }
  if ((m = M(/^\/projects\/(\d+)\/files\/deliverables\/(\d+)\/download$/)) && method === 'get') {
    const b = db.blobs.get('deliverable:' + m[2]); return b ? J(b) : notFound(config, '文件')
  }
  if ((m = M(/^\/projects\/(\d+)\/files\/docs$/)) && method === 'post') {
    const file = body.get('file')
    const d = { id: nid(), projectId: +m[1], category: body.get('category'), fileName: file.name, sizeBytes: file.size, uploadedBy: '访客', uploadedAt: nowIso() }
    db.docs.push(d); db.blobs.set('doc:' + d.id, file)
    return J({ id: d.id, parseId: null })
  }
  if ((m = M(/^\/projects\/(\d+)\/files\/docs\/(\d+)\/category$/)) && method === 'put') {
    const d = db.docs.find(x => x.id === +m[2]); if (d) d.category = body.category
    return J({ id: +m[2] })
  }
  if ((m = M(/^\/projects\/(\d+)\/files\/docs\/(\d+)$/)) && method === 'delete') {
    db.docs = db.docs.filter(x => x.id !== +m[2]); db.blobs.delete('doc:' + m[2])
    return J({ id: +m[2] })
  }
  if ((m = M(/^\/projects\/(\d+)\/files\/docs\/(\d+)\/download$/)) && method === 'get') {
    const b = db.blobs.get('doc:' + m[2]); return b ? J(b) : notFound(config, '文件')
  }
  if (/\/files\/(docs\/\d+|deliverables\/\d+)\/parse$/.test(path) || /\/reparse$/.test(path)) {
    return fail(config, 400, '访客模式下不支持造价解析')
  }

  // ===== 投标台账 =====
  const bidRow = (b) => ({ ...b, ownerName: memberOf(b.ownerMemberId)?.name || null,
    fileCount: db.bidFiles.filter(f => f.bidId === b.id).length })
  if (path === '/bids' && method === 'get') {
    let rows = db.bids.map(bidRow)
    if (params.q) { const q = String(params.q); rows = rows.filter(r => r.name.includes(q) || r.client.includes(q) || (r.agency || '').includes(q)) }
    if (params.status) rows = rows.filter(r => r.status === params.status)
    if (params.year) rows = rows.filter(r => (r.deadline || r.createdAt || '').startsWith(String(params.year)))
    const won = db.bids.filter(b => b.status === '已中标').length
    const decided = db.bids.filter(b => b.status === '已中标' || b.status === '未中标').length
    return J({ rows: pageOf(rows, params), total: rows.length, summary: {
      total: db.bids.length, won,
      winRate: decided ? Math.round(won / decided * 1000) / 10 : null,
      winAmount: sum(db.bids.filter(b => b.status === '已中标'), b => b.winAmount) } })
  }
  if (path === '/bids' && method === 'post') {
    const b = { id: nid(), ...body, projectId: null, createdAt: new Date().toISOString().slice(0,19).replace('T',' ') }
    db.bids.push(b); return J({ id: b.id })
  }
  if ((m = M(/^\/bids\/(\d+)$/)) && method === 'get') {
    const b = db.bids.find(x => x.id === +m[1]); if (!b) return notFound(config, '投标记录')
    return J({ ...bidRow(b), projectCode: projectOf(b.projectId)?.code || null,
      files: db.bidFiles.filter(f => f.bidId === b.id) })
  }
  if ((m = M(/^\/bids\/(\d+)$/)) && method === 'put') {
    const b = db.bids.find(x => x.id === +m[1]); if (!b) return notFound(config, '投标记录')
    Object.assign(b, body); return J({ id: b.id })
  }
  if ((m = M(/^\/bids\/(\d+)$/)) && method === 'delete') {
    db.bids = db.bids.filter(x => x.id !== +m[1])
    db.bidFiles = db.bidFiles.filter(f => f.bidId !== +m[1])
    return J({ id: +m[1] })
  }
  if ((m = M(/^\/bids\/(\d+)\/files$/)) && method === 'post') {
    const file = body.get('file'); const category = body.get('category')
    const f = { id: nid(), bidId: +m[1], category, fileName: file.name, sizeBytes: file.size,
      uploadedBy: '访客', uploadedAt: new Date().toISOString().slice(0,19).replace('T',' ') }
    db.bidFiles.push(f); db.blobs.set('bidfile:' + f.id, file)
    return J({ id: f.id, fileName: f.fileName })
  }
  if ((m = M(/^\/bids\/(\d+)\/files\/(\d+)\/download$/)) && method === 'get') {
    const b = db.blobs.get('bidfile:' + m[2]); return b ? J(b) : notFound(config, '文件')
  }
  if ((m = M(/^\/bids\/(\d+)\/files\/(\d+)$/)) && method === 'delete') {
    db.bidFiles = db.bidFiles.filter(f => f.id !== +m[2]); return J({ id: +m[2] })
  }
  if ((m = M(/^\/bids\/(\d+)\/generate-project$/)) && method === 'post') {
    const b = db.bids.find(x => x.id === +m[1]); if (!b) return notFound(config, '投标记录')
    if (b.status !== '已中标') return fail(config, 400, '只有已中标的投标才能生成项目')
    if (b.projectId) return fail(config, 400, '已生成过项目，不能重复生成')
    const p = { id: nid(), code: 'ZJ-' + new Date().getFullYear() + '-' + String(db.projects.length + 1).padStart(3, '0'),
      name: b.name, client: b.client, bizType: body.bizType, professionalType: body.professionalType || null,
      status: '编制中', ownerMemberId: b.ownerMemberId, fee: b.winAmount || 0, team: [], seals: [] }
    db.projects.push(p); b.projectId = p.id
    return J({ projectId: p.id, code: p.code })
  }

  // ===== 合同 =====
  if (path === '/contracts' && method === 'get') {
    let rows = db.contracts.map(contractListRow)
    if (params.q) { const q = String(params.q); rows = rows.filter(r => r.name.includes(q) || r.no.includes(q) || (r.partyA || '').includes(q)) }
    if (params.type) rows = rows.filter(r => r.type === params.type)
    rows.sort((a, b) => (b.signDate || '').localeCompare(a.signDate || '') || b.id - a.id)
    return J({ rows: pageOf(rows, params), total: rows.length })
  }
  if (path === '/contracts' && method === 'post') {
    const year = (body.signDate || today()).slice(0, 4)
    let no = body.no?.trim() || null
    if (no && db.contracts.some(x => x.no === no)) return fail(config, 400, '合同编号已存在')
    if (!no) {
      const prefix = `HT-${year}-`
      const seqs = db.contracts.map(x => x.no).filter(n => n && n.startsWith(prefix))
        .map(n => parseInt(n.slice(prefix.length), 10)).filter(n => !Number.isNaN(n))
      no = prefix + String((seqs.length ? Math.max(...seqs) : 0) + 1).padStart(3, '0')
    }
    const c = {
      id: nid(), no,
      name: body.name, type: body.type, partyA: body.partyA ?? null, amount: body.amount ?? null,
      amountNote: body.amountNote ?? null, signDate: body.signDate ?? null, status: body.status,
      createdBy: '访客', createdAt: nowIso()
    }
    db.contracts.push(c)
    return J({ id: c.id, no: c.no })
  }
  if ((m = M(/^\/contracts\/(\d+)$/)) && method === 'get') {
    const c = contractOf(+m[1]); if (!c) return notFound(config, '合同')
    const projects = db.links.filter(l => l.contractId === c.id).map(l => {
      const p = projectOf(l.projectId); if (!p) return null
      const recs = db.receipts.filter(r => r.projectId === p.id)
      const crec = recs.filter(r => r.contractId === c.id)
      return { id: p.id, code: p.code, name: p.name, client: p.client, bizType: p.bizType, status: p.status, fee: p.fee, isPrimary: l.isPrimary, receivedTotal: sum(recs.filter(r => r.isReceived), r => r.amount), contractReceived: sum(crec.filter(r => r.isReceived), r => r.amount), contractInvoiced: sum(crec, r => r.amount) }
    }).filter(Boolean)
    const receipts = db.receipts.filter(r => r.contractId === c.id).map(r => {
      const p = projectOf(r.projectId)
      return { id: r.id, projectId: r.projectId, projectCode: p?.code ?? '', projectName: p?.name ?? '', date: r.date, amount: r.amount, method: r.method, handler: r.handler, note: r.note, invoiceNo: r.invoiceNo, invoiceFileName: r.invoiceFileName ?? null, isReceived: r.isReceived, receivedDate: r.receivedDate }
    })
    return J({
      contract: { id: c.id, no: c.no, name: c.name, type: c.type, partyA: c.partyA, amount: c.amount, amountNote: c.amountNote, signDate: c.signDate, status: c.status, createdAt: c.createdAt, createdBy: c.createdBy },
      files: db.contractFiles.filter(f => f.contractId === c.id),
      projects, receipts,
      receivedTotal: sum(receipts.filter(r => r.isReceived), r => r.amount),
      invoicedTotal: sum(receipts, r => r.amount)
    })
  }
  if ((m = M(/^\/contracts\/(\d+)$/)) && method === 'put') {
    const c = contractOf(+m[1]); if (!c) return notFound(config, '合同')
    const no = body.no?.trim() || null
    if (!no) return fail(config, 400, '合同编号不能为空')
    if (db.contracts.some(x => x.id !== c.id && x.no === no)) return fail(config, 400, '合同编号已存在')
    Object.assign(c, { no, name: body.name, type: body.type, partyA: body.partyA ?? null, amount: body.amount ?? null, amountNote: body.amountNote ?? null, signDate: body.signDate ?? null, status: body.status })
    return J({ id: c.id })
  }
  if ((m = M(/^\/contracts\/(\d+)$/)) && method === 'delete') {
    const cid = +m[1]
    db.contracts = db.contracts.filter(c => c.id !== cid)
    db.links = db.links.filter(l => l.contractId !== cid)
    db.contractFiles = db.contractFiles.filter(f => f.contractId !== cid)
    return J({ id: cid })
  }
  if ((m = M(/^\/contracts\/(\d+)\/link$/)) && method === 'post') {
    if (db.links.some(l => l.contractId === +m[1] && l.projectId === body.projectId)) return fail(config, 400, '已关联该项目')
    db.links.push({ projectId: body.projectId, contractId: +m[1], isPrimary: !!body.isPrimary })
    return J({ ok: true })
  }
  if ((m = M(/^\/contracts\/(\d+)\/link\/(\d+)$/)) && method === 'delete') {
    db.links = db.links.filter(l => !(l.contractId === +m[1] && l.projectId === +m[2]))
    return J({ ok: true })
  }
  if ((m = M(/^\/contracts\/(\d+)\/files$/)) && method === 'get') {
    return J(db.contractFiles.filter(f => f.contractId === +m[1]))
  }
  if ((m = M(/^\/contracts\/(\d+)\/files$/)) && method === 'post') {
    const file = body.get('file')
    const f = { id: nid(), contractId: +m[1], fileName: file.name, sizeBytes: file.size, uploadedBy: '访客', uploadedAt: nowIso() }
    db.contractFiles.push(f); db.blobs.set('contractFile:' + f.id, file)
    return J({ id: f.id })
  }
  if ((m = M(/^\/contracts\/(\d+)\/files\/(\d+)$/)) && method === 'delete') {
    db.contractFiles = db.contractFiles.filter(f => f.id !== +m[2]); db.blobs.delete('contractFile:' + m[2])
    return J({ id: +m[2] })
  }
  if ((m = M(/^\/contracts\/(\d+)\/files\/(\d+)\/download$/)) && method === 'get') {
    const b = db.blobs.get('contractFile:' + m[2]); return b ? J(b) : notFound(config, '文件')
  }

  // ===== 收费台账 =====
  if (path === '/fees' && method === 'get') {
    const rows = db.projects.map(p => {
      const recs = db.receipts.filter(r => allocsOf(r).some(a => a.projectId === p.id))
      const link = db.links.filter(l => l.projectId === p.id).sort((a, b) => (b.isPrimary ? 1 : 0) - (a.isPrimary ? 1 : 0))[0]
      const c = link ? contractOf(link.contractId) : null
      return {
        id: p.id, code: p.code, name: p.name, client: p.client, status: p.status, fee: p.fee,
        received: allocSumFor(p.id, undefined, true),
        invoiced: allocSumFor(p.id, undefined, false),
        lastReceiptDate: recs.length ? recs.map(r => r.date).sort().slice(-1)[0] : null,
        receiptCount: recs.length,
        contractNo: c?.no ?? null, contractName: c?.name ?? null
      }
    })
    return J({ rows: pageOf(rows, params), total: rows.length, totals: { feeTotal: sum(rows, r => r.fee), receivedTotal: sum(rows, r => r.received), invoicedTotal: sum(rows, r => r.invoiced), projectCount: rows.length } })
  }
  if (path === '/fees/by-contract' && method === 'get') {
    const projRow = (p, cid) => ({ id: p.id, code: p.code, name: p.name, client: p.client, status: p.status, fee: p.fee,
      invoiced: allocSumFor(p.id, cid, false), received: allocSumFor(p.id, cid, true) })
    const linked = new Set(db.links.map(l => l.projectId))
    const rows = db.contracts.map(c => {
      const ps = db.links.filter(l => l.contractId === c.id).map(l => projectOf(l.projectId)).filter(Boolean).map(p => projRow(p, c.id))
      const isUnalloc = (r) => allocsOf(r).every(a => a.amount == null)
      const unInv = sum(db.receipts.filter(r => r.contractId === c.id && isUnalloc(r)), r => r.amount)
      const unRec = sum(db.receipts.filter(r => r.contractId === c.id && r.isReceived && isUnalloc(r)), r => r.amount)
      return { id: c.id, no: c.no, name: c.name, partyA: c.partyA, amount: c.amount, projectCount: ps.length,
        fee: sum(ps, x => x.fee), invoiced: sum(ps, x => x.invoiced) + unInv, received: sum(ps, x => x.received) + unRec,
        unallocatedInvoiced: unInv, unallocatedReceived: unRec, projects: ps }
    })
    const un = db.projects.filter(p => !linked.has(p.id)).map(p => projRow(p, null))
    if (un.length) rows.push({ id: null, no: null, name: '未关联合同', partyA: null, amount: null, projectCount: un.length,
      fee: sum(un, x => x.fee), invoiced: sum(un, x => x.invoiced), received: sum(un, x => x.received), projects: un })
    return J({ rows })
  }
  if (path === '/fees/receipts' && method === 'get') {
    let rows = db.receipts.map(feesReceiptRow)
    if (params.projectId) rows = rows.filter(r => (r.allocations || []).some(a => a.projectId === +params.projectId))
    if (params.contractId) rows = rows.filter(r => r.contractId === +params.contractId)
    if (params.q) { const q = String(params.q); rows = rows.filter(r => r.projectName.includes(q) || r.projectCode.includes(q) || (r.contractNo || '').includes(q) || (r.contractName || '').includes(q)) }
    rows.sort((a, b) => (b.date || '').localeCompare(a.date || '') || b.id - a.id)
    return J({ rows: pageOf(rows, params), total: sum(rows, r => r.amount), receivedTotal: sum(rows.filter(r => r.isReceived), r => r.amount), count: rows.length })
  }

  // ===== 资料库 =====
  if (path === '/library' && method === 'get') {
    let rows = [...db.library]
    if (params.category) rows = rows.filter(r => r.category === params.category)
    if (params.q) rows = rows.filter(r => r.name.includes(String(params.q)))
    rows.sort((a, b) => (b.isPinned - a.isPinned) || (b.uploadedAt || '').localeCompare(a.uploadedAt || ''))
    return J({ rows: pageOf(rows, params), total: rows.length })
  }
  if (path === '/library' && method === 'post') {
    const file = body.get('file')
    const d = {
      id: nid(), name: body.get('name') || file.name.replace(/\.[^.]+$/, ''), category: body.get('category'),
      format: (file.name.split('.').pop() || '').toUpperCase(), sizeBytes: file.size,
      uploadedBy: '访客', uploadedAt: nowIso(), isPinned: false, description: null
    }
    db.library.push(d); db.blobs.set('library:' + d.id, file)
    return J({ id: d.id })
  }
  if ((m = M(/^\/library\/(\d+)$/)) && method === 'put') {
    const d = db.library.find(x => x.id === +m[1]); if (d) Object.assign(d, { name: body.name, category: body.category, description: body.description || null, isPinned: !!body.isPinned })
    return J({ id: +m[1] })
  }
  if ((m = M(/^\/library\/(\d+)$/)) && method === 'delete') {
    db.library = db.library.filter(x => x.id !== +m[1]); db.blobs.delete('library:' + m[1])
    return J({ id: +m[1] })
  }
  if ((m = M(/^\/library\/(\d+)\/download$/)) && method === 'get') {
    const b = db.blobs.get('library:' + m[1]); return b ? J(b) : notFound(config, '文件')
  }

  // ===== 流程模板 =====
  if (path === '/forms/templates' && method === 'get') return J(JSON.parse(JSON.stringify(formTemplates.filter(x => x.isActive))))
  if (path === '/forms/templates/all' && method === 'get') return J(JSON.parse(JSON.stringify(formTemplates)))
  if (path === '/forms/templates/design' && method === 'post') {
    if (body.templateId) {
      const tpl = formTemplates.find(x => x.id === body.templateId); if (!tpl) return fail(config, 400, '模板不存在')
      tpl.name = body.name || tpl.name; tpl.code = body.code || tpl.code; tpl.desc = body.desc
      tpl.designJson = body.designJson; tpl.fieldsJson = JSON.stringify(body.fields || [])
      tpl.version = (tpl.version || 1) + 1; tpl.versionId = nid(); tpl.isActive = true
      return J({ id: tpl.id })
    }
    const tpl = { id: nid(), key: 'design-' + nid(), name: body.name, code: body.code || 'LC', desc: body.desc,
      kind: 'design', version: 1, versionId: nid(), isActive: true, schemaJson: '{}',
      fieldsJson: JSON.stringify(body.fields || []), previewHtml: '', designJson: body.designJson }
    formTemplates.push(tpl); return J({ id: tpl.id })
  }
  if ((m = M(/^\/forms\/templates\/(\d+)\/copy-as-design$/)) && method === 'post') {
    const src = formTemplates.find(x => x.id === +m[1]); if (!src) return fail(config, 400, '模板不存在')
    const tpl = { ...JSON.parse(JSON.stringify(src)), id: nid(), key: 'design-' + nid(),
      name: src.name + '（在线设计版）', kind: 'design', version: 1, versionId: nid(),
      designJson: src.kind === 'xlsx' ? previewToDesign(src.previewHtml) : YONGYIN_DESIGN, previewHtml: '' }
    formTemplates.push(tpl); return J({ id: tpl.id })
  }
  if ((m = M(/^\/forms\/templates\/(\d+)\/copy$/)) && method === 'post') {
    const src = formTemplates.find(x => x.id === +m[1]); if (!src) return notFound(config, '模板')
    const tpl = { ...JSON.parse(JSON.stringify(src)), id: nid(), name: src.name + '（副本）', version: 1, versionId: nid() }
    formTemplates.push(tpl); return J({ id: tpl.id })
  }
  if ((m = M(/^\/forms\/templates\/(\d+)\/active$/)) && method === 'post') {
    const tpl = formTemplates.find(x => x.id === +m[1]); if (tpl) tpl.isActive = !!body.active
    return J({ id: +m[1] })
  }
  if ((m = M(/^\/forms\/templates\/(\d+)$/)) && method === 'put') {
    const tpl = formTemplates.find(x => x.id === +m[1])
    if (tpl) { tpl.name = body.name; tpl.code = body.code; tpl.desc = body.desc
      if (body.fields) tpl.fieldsJson = JSON.stringify(body.fields) }
    return J({ id: +m[1] })
  }
  if (path === '/forms/fill-context' && method === 'get') return J({ userName: '访客', department: '工程咨询事业部', today: today() })
  if (path === '/forms/records' && method === 'get') {
    let rows = [...db.records]
    if (params.templateId) rows = rows.filter(r => r.templateId === +params.templateId)
    if (params.q) { const q = String(params.q); rows = rows.filter(r => r.no.includes(q) || (r.filledByName || '').includes(q) || r.dataJson.includes(q)) }
    if (params.filledBy) rows = rows.filter(r => (r.filledByName || '').includes(String(params.filledBy)))
    if (params.from) rows = rows.filter(r => r.createdAt.slice(0, 10) >= params.from)
    if (params.to) rows = rows.filter(r => r.createdAt.slice(0, 10) <= params.to)
    rows.sort((a, b) => b.id - a.id)
    return J({ rows: pageOf(rows, params), total: rows.length })
  }
  if (path === '/forms/records' && method === 'post') {
    const tpl = formTemplates.find(t => t.id === body.templateId); if (!tpl) return fail(config, 400, '模板不存在')
    const year = new Date().getFullYear()
    const count = db.records.filter(r => r.no.startsWith(`${tpl.code}-${year}-`)).length
    const byKey = tpl.kind === 'schema' ? JSON.parse(tpl.schemaJson).byKey : null
    const rec = {
      id: nid(), no: `${tpl.code}-${year}-${String(count + 1).padStart(3, '0')}`, templateId: tpl.id,
      templateName: tpl.name, templateKey: tpl.key, templateKind: tpl.kind, templateVersionId: tpl.versionId || null,
      status: body.status === '草稿' ? '草稿' : '已保存', departmentId: 1,
      dataJson: JSON.stringify(body.data || {}),
      fieldsJson: tpl.fieldsJson || null, previewHtml: tpl.previewHtml || null, designJson: tpl.designJson || null, schemaJson: tpl.schemaJson,
      filledByName: byKey ? (body.data?.[byKey] ?? null) : '访客',
      createdAt: nowIso(), updatedAt: nowIso()
    }
    db.records.push(rec)
    return J({ id: rec.id, no: rec.no })
  }
  if ((m = M(/^\/forms\/records\/(\d+)\/download$/)) && method === 'get') {
    const r = db.records.find(x => x.id === +m[1]); if (!r) return notFound(config, '记录')
    const data = JSON.parse(r.dataJson)
    const text = Object.entries(data).map(([k, v]) => `${k}：${v}`).join('\n')
    return J(new Blob([`${r.templateName}（${r.no}）\n` + text], { type: 'application/vnd.openxmlformats-officedocument.wordprocessingml.document' }))
  }
  if ((m = M(/^\/forms\/records\/(\d+)$/)) && method === 'get') {
    const r = db.records.find(x => x.id === +m[1]); if (!r) return notFound(config, '记录')
    return J(r)
  }
  if ((m = M(/^\/forms\/records\/(\d+)$/)) && method === 'put') {
    const r = db.records.find(x => x.id === +m[1])
    if (r) { r.dataJson = JSON.stringify(body.data || {}); if (body.status) r.status = body.status; r.updatedAt = nowIso() }
    return J({ id: +m[1] })
  }
  if ((m = M(/^\/forms\/records\/(\d+)$/)) && method === 'delete') {
    db.records = db.records.filter(x => x.id !== +m[1])
    return J({ id: +m[1] })
  }

  return fail(config, 404, '访客模式下该功能不可用')
}
