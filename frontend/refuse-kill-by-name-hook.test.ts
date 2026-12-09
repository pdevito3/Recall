import { spawnSync } from 'node:child_process'
import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'

import { describe, expect, it } from 'vitest'
import * as z from 'zod'

const repoRoot = resolve(import.meta.dirname, '..')

const settingsSchema = z.object({
  hooks: z.object({ PreToolUse: z.array(z.object({ matcher: z.string(), hooks: z.array(z.object({ command: z.string() })) })) }),
})

function runHook(command: string) {
  const settings = settingsSchema.parse(JSON.parse(readFileSync(resolve(repoRoot, '.claude/settings.json'), 'utf8')))
  const hook = settings.hooks.PreToolUse.find((candidate) => candidate.matcher === 'Bash')?.hooks.find((candidate) => candidate.command.includes('refuse-kill-by-name'))

  return spawnSync('sh', ['-c', hook?.command ?? 'exit 99'], {
    input: JSON.stringify({ tool_name: 'Bash', tool_input: { command } }),
    env: { ...process.env, CLAUDE_PROJECT_DIR: repoRoot },
    encoding: 'utf8',
  })
}

describe('the agent hook that refuses a kill of the stack processes by name', () => {
  it.each([
    'pkill dotnet',
    'pkill -f vite',
    'pkill -9 -f "dotnet run"',
    "pkill -f 'dotnet.*Recall.AppHost'",
    'killall node',
    'killall -9 dotnet node',
    '/usr/bin/pkill -f node_modules/.bin/vite',
    'sudo pkill node',
    'dotnet aspire ps; pkill -f vite || true',
    'cd frontend && killall Node',
    'pkill -f Recall.AppHost',
    'killall Recall.AppHost',
    'pkill -f aspire',
    'kill $(pgrep dotnet)',
    'kill -9 "$(pgrep -f vite)"',
    'kill `pidof node`',
    'pgrep -f Recall.AppHost | xargs kill',
    'timeout 5 pkill node',
    'time -p sudo -u paul nice -n 5 pkill -f dotnet',
    'pkill -f Recall.Server',
    'pgrep -f Recall.Server | xargs kill',
    'pids=$(pgrep dotnet); kill $pids',
  ])('refuses %s', (command) => {
    const result = runHook(command)

    expect(result.status).toBe(2)
    expect(result.stderr).toContain('Do not kill dotnet, node, vite, aspire, Recall.AppHost, or Recall.Server by name')
  })

  it.each([
    'kill 12345',
    // A kill of literal pids passes, even when the line also looks for a stack process with pgrep.
    'kill 12345; sleep 1; pgrep -f dotnet',
    'kill 12345 && pgrep -fl vite || echo gone',
    'pgrep -fl dotnet; kill 4242',
    'kill -0 4242 && echo alive; pgrep node',
    'kill -s TERM 4242; pgrep dotnet',
    'kill 4242; rg -n "pgrep node" docs',
    'pkill -f chromium',
    "pkill -f 'Recall.Transcriber'",
    'killall Simulator',
    'echo "pkill node"',
    'git commit -m "do not run pkill node"',
    'grep -rn "killall dotnet" docs',
    'pgrep -fl vite',
    'kill $(pgrep -f chromium)',
    'kill $(cat artifacts/verify/server.pid)',
    'timeout 5 pkill -f chromium',
    '.agents/skills/verify-recall/scripts/cleanup.sh',
  ])('allows %s', (command) => {
    const result = runHook(command)

    expect(result.status).toBe(0)
    expect(result.stderr).toBe('')
  })
})
