// A PreToolUse hook. Exit code 2 refuses the Bash command and gives stderr to the agent.
// It refuses pkill and killall of dotnet, node, or vite. Other worktrees and the user run the same processes, so a kill by
// name stops their stacks too. A guard against a habit, not a security boundary.
import { readFileSync } from 'node:fs'

import { commandSegments } from './command-segments.mjs'

const refusal = `Do not kill dotnet, node, or vite by name. Other worktrees and the user run the same processes.
To stop the stack of this checkout, run .agents/skills/verify-recall/scripts/cleanup.sh, or dotnet aspire stop --apphost Recall.AppHost.
To stop one process that you started, run kill with its pid.`

const prefixes = new Set(['sudo', 'time', 'env', 'exec', 'nohup', 'command', 'then', 'do', 'else', '!', '{'])
const killers = new Set(['pkill', 'killall'])
const stackProcess = /(^|[^\w-])(dotnet|node|vite)($|[^\w-])/i

function killsStackByName(segment) {
  const words = segment.trim().split(/\s+/)
  let i = 0
  while (i < words.length && (/^\w+=/.test(words[i]) || prefixes.has(words[i]))) i++
  if (!killers.has(words[i]?.split('/').at(-1))) return false
  return words.slice(i + 1).some((word) => !word.startsWith('-') && stackProcess.test(word))
}

const { tool_input: toolInput } = JSON.parse(readFileSync(0, 'utf8'))
if (commandSegments(toolInput.command, { keepQuotedText: true }).some(killsStackByName)) {
  console.error(refusal)
  process.exit(2)
}
