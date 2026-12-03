import fs from 'node:fs'
import path from 'node:path'

const root = path.resolve('node_modules', 'recharts')
const compatPattern = /import\s+([A-Za-z_$][\w$]*)\s+from\s+(['"])es-toolkit\/compat\/([A-Za-z_$][\w$]*)\2\s*;?/g

let filesScanned = 0
let filesChanged = 0
let replacements = 0

function walk(dir){
  if(!fs.existsSync(dir)) return []
  const out = []
  for(const entry of fs.readdirSync(dir, { withFileTypes: true })){
    const full = path.join(dir, entry.name)
    if(entry.isDirectory()) out.push(...walk(full))
    else if(/\.(mjs|js|jsx|ts|tsx)$/.test(entry.name)) out.push(full)
  }
  return out
}

if(!fs.existsSync(root)){
  console.log('[patch-recharts-vite8] Recharts is not installed; skipping.')
  process.exit(0)
}

for(const file of walk(root)){
  filesScanned += 1
  const before = fs.readFileSync(file, 'utf8')
  let localReplacements = 0
  const after = before.replace(compatPattern, (_match, localName, quote, exportName) => {
    localReplacements += 1
    if(localName === exportName){
      return `import { ${exportName} } from ${quote}es-toolkit/compat${quote};`
    }
    return `import { ${exportName} as ${localName} } from ${quote}es-toolkit/compat${quote};`
  })

  if(after !== before){
    fs.writeFileSync(file, after)
    filesChanged += 1
    replacements += localReplacements
  }
}

console.log(`[patch-recharts-vite8] scanned=${filesScanned} changed=${filesChanged} replacements=${replacements}`)

if(replacements === 0){
  console.log('[patch-recharts-vite8] No es-toolkit/compat/* default imports found. This is OK if Recharts is already fixed upstream.')
}
