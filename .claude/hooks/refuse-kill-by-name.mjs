// A PreToolUse hook. Exit code 2 refuses the Bash command and gives stderr to the agent.
// It refuses a kill of the stack processes by name: pkill or killall of a stack process, and a kill whose pids come from
// pgrep or pidof of one, through $(...), a variable, or xargs. A kill of literal pids always passes. Other worktrees and the user run the same processes, so a kill by name stops their stacks too.
// A guard against a habit, not a security boundary: it reads each command of the line after its wrappers, but
// `sh -c '...'`, `eval`, and an alias go through.
import { readFileSync } from 'node:fs'

import { commandSegments } from './command-segments.mjs'

const refusal = `Do not kill dotnet, node, vite, aspire, Recall.AppHost, or Recall.Server by name. Other worktrees and the user run the same processes.
To stop the stack of this checkout, run .agents/skills/verify-recall/scripts/cleanup.sh, or dotnet aspire stop --apphost Recall.AppHost.
To stop one process that you started, run kill with its pid.`

// The words that run the command after them: shell keywords and wrapper programs. Each wrapper names its options that
// take a value, and the count of operands before the command, such as the duration of timeout.
const wrapper = (optionsWithValue = [], operands = 0) => ({ optionsWithValue: new Set(optionsWithValue), operands })
const wrappers = new Map([
  ...['!', '{', 'then', 'do', 'else', 'if', 'elif', 'while', 'until', 'nohup', 'builtin', 'unbuffer'].map((name) => [name, wrapper()]),
  ['command', wrapper()],
  ['exec', wrapper(['-a'])],
  ['time', wrapper(['-f', '-o'])],
  ['env', wrapper(['-u', '-C', '-S', '-P', '--unset', '--chdir', '--split-string'])],
  ['sudo', wrapper(['-u', '-g', '-C', '-D', '-p', '-r', '-t', '-T', '-U', '--user', '--group', '--chdir', '--prompt'])],
  ['doas', wrapper(['-u', '-C'])],
  ['nice', wrapper(['-n', '--adjustment'])],
  ['ionice', wrapper(['-c', '-n', '-p'])],
  ['stdbuf', wrapper(['-i', '-o', '-e'])],
  ['caffeinate', wrapper(['-t', '-w'])],
  ['watch', wrapper(['-n', '--interval'])],
  ['timeout', wrapper(['-s', '-k', '--signal', '--kill-after'], 1)],
  ['gtimeout', wrapper(['-s', '-k', '--signal', '--kill-after'], 1)],
  ['xargs', wrapper(['-a', '-d', '-E', '-I', '-J', '-L', '-n', '-P', '-R', '-s'])],
])

const killersByName = new Set(['pkill', 'killall'])
const pidFinders = new Set(['pgrep', 'pidof'])
const stackProcess = /(^|[^\w-])(dotnet|node|vite|aspire|Recall\.AppHost|Recall\.Server)($|[^\w-])/i

const programName = (word) => word?.split('/').at(-1)

// The words of a segment from its command on, after the variable assignments and the wrappers.
function commandWords(segment) {
  const words = segment.trim().split(/\s+/)
  let i = 0
  while (i < words.length) {
    if (/^\w+=/.test(words[i])) {
      i++
      continue
    }
    const runner = wrappers.get(programName(words[i]))
    if (!runner) break
    i++
    while (words[i]?.startsWith('-') && words[i] !== '--') i += runner.optionsWithValue.has(words[i]) ? 2 : 1
    if (words[i] === '--') i++
    i += runner.operands
  }
  return words.slice(i)
}

const namesStackProcess = (words) => words.some((word) => !word.startsWith('-') && stackProcess.test(word))

// pgrep or pidof of a stack process, anywhere in the segment, as in `kill "$(pgrep dotnet)"`.
function findsStackPids(words) {
  const finder = words.findIndex((word) => pidFinders.has(programName(word)))
  return finder >= 0 && namesStackProcess(words.slice(finder + 1))
}

// kill 12345, kill -9 12345, kill -s TERM 12345, and kill %1 name each pid. kill $pid, kill $(pgrep ...), and a kill
// that xargs gives the pids to do not.
function killsLiteralPids(words) {
  const args = words.slice(1)
  const pids = args.filter((arg, i) => !arg.startsWith('-') && !['-s', '-n'].includes(args[i - 1]))
  return pids.length > 0 && pids.every((pid) => /^%?\d+$/.test(pid))
}

function killsStackByName(command) {
  const commands = commandSegments(command, { keepQuotedText: true }).map(commandWords)
  if (commands.some((words) => killersByName.has(programName(words[0])) && namesStackProcess(words.slice(1)))) return true
  return commands.some((words) => programName(words[0]) === 'kill' && !killsLiteralPids(words)) && commands.some(findsStackPids)
}

const { tool_input: toolInput } = JSON.parse(readFileSync(0, 'utf8'))
if (killsStackByName(toolInput.command)) {
  console.error(refusal)
  process.exit(2)
}
