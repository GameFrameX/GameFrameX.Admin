import {readFileSync, writeFileSync} from 'node:fs'
import {execSync} from 'node:child_process'
import {parse as parseSFC} from '@vue/compiler-sfc'
import {baseParse, NodeTypes} from '@vue/compiler-dom'

const ROOT = '/Users/blank/Documents/GithubWorks/GameFrameX/Admin/GameFrameX.Admin.Unified.Vue'
const files = execSync(`grep -rl "BaseEditDialog" ${ROOT}/src/views`, {encoding: 'utf8'})
  .trim().split('\n').map(f => f.replace(ROOT + '/', '')).sort()

const CONTROL_TAGS = new Set([
  'InputText', 'Textarea', 'Select', 'MultiSelect', 'InputNumber', 'DatePicker',
  'Password', 'ToggleSwitch', 'RadioButton', 'Checkbox', 'ColorPicker', 'FileUpload',
  'Chips', 'Tree', 'MultiSelect', 'AutoComplete', 'Slider', 'InputOtp', 'InputMask',
  'TreeSelect', 'Cascadeselect', 'CascadeSelect', 'Editor', 'RichEditor',
])

function walk(node, fn, parent = null) {
  if (node.type === NodeTypes.ROOT) {
    for (const c of node.children) walk(c, fn, parent)
    return
  }
  if (node.type === NodeTypes.ELEMENT) {
    fn(node, parent)
    for (const c of node.children) walk(c, fn, node)
  } else if (node.type === NodeTypes.FOR || node.type === NodeTypes.IF) {
    for (const c of node.children) walk(c, fn, parent)
  }
}

function attrOf(el, name) {
  const p = el.props.find(x => x.type === NodeTypes.ATTRIBUTE && x.name === name)
  return p ? {static: true, value: p.value?.content} : null
}
function boundAttr(el, name) {
  const p = el.props.find(x => x.type === NodeTypes.DIRECTIVE && x.name === 'bind' && x.arg?.content === name)
  if (!p) return null
  const exp = p.exp?.content
  return exp ? {static: false, value: exp} : null
}

const report = []
for (const rel of files) {
  const src = readFileSync(`${ROOT}/${rel}`, 'utf8')
  const {descriptor} = parseSFC(src, {filename: rel})
  if (!descriptor.template) continue
  const tpl = descriptor.template
  const ast = baseParse(tpl.content, {comments: false})
  const lines = tpl.content.split('\n')
  const lineOf = (off) => {
    let n = 1
    for (let i = 0; i < off && i < tpl.content.length; i++) if (tpl.content[i] === '\n') n++
    return n
  }

  // find BaseEditDialog
  let dialog = null
  walk(ast, (el) => {
    if (el.tag === 'BaseEditDialog') dialog = el
  })
  if (!dialog) { report.push(`### ${rel}\n  !! no BaseEditDialog element`); continue }

  const out = [`### ${rel}`]
  // collect all elements within dialog
  const all = []
  walk(dialog, (el, parent) => all.push({el, parent}))
  const tags = new Set(all.map(x => x.el.tag))
  out.push(`  tags: ${[...tags].sort().join(', ')}`)

  for (const {el, parent} of all) {
    if (!CONTROL_TAGS.has(el.tag)) continue
    // skip hidden
    const typeAttr = attrOf(el, 'type')
    if (typeAttr && typeAttr.value === 'hidden') continue
    const vm = el.props.find(x => x.type === NodeTypes.DIRECTIVE && x.name === 'model')
    const modelExpr = vm?.exp?.content || null
    const nameB = boundAttr(el, 'name')
    const nameA = attrOf(el, 'name')
    out.push(`  - <${el.tag}> line ${lineOf(el.loc.start.offset)} model=${modelExpr} name=${nameB ? ':' + nameB.value : (nameA ? nameA.value : '-')}`)
    const txt = tpl.content.slice(el.loc.start.offset, el.loc.end.offset).replace(/\s+/g, ' ').slice(0, 220)
    out.push(`      ${txt}`)
  }
  report.push(out.join('\n'))
}
writeFileSync('/tmp/fh/report.txt', report.join('\n'))
console.log('files:', files.length, 'report bytes:', report.join('\n').length)
