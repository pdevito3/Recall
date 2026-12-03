/**
 * Decides when a recording holds the Screen Wake Lock. A phone whose screen sleeps stops the mic, so the lock is held for
 * the life of the recording. The browser takes the lock away when the page is hidden, so the recording asks again when the
 * page shows. A refusal is final until the page shows again, so a browser that refuses is not asked in a loop.
 */

export type ScreenLock = 'none' | 'asking' | 'held' | 'refused'

export interface ScreenWake {
  isRecording: boolean
  isVisible: boolean
  lock: ScreenLock
}

/** `lost` is the release of the lock by the browser or by this tab. `ended` is the end of the recording by any path. */
export type ScreenWakeEvent = 'shown' | 'hidden' | 'granted' | 'refused' | 'lost' | 'ended'

/** What the shell does after a step: ask the browser for the lock, or release the lock that it holds. */
export type ScreenWakeEffect = 'ask' | 'release' | null

export interface ScreenWakeStep {
  state: ScreenWake
  effect: ScreenWakeEffect
}

function settle(state: ScreenWake): ScreenWakeStep {
  if (state.lock === 'held' && !state.isRecording) return { state: { ...state, lock: 'none' }, effect: 'release' }
  if (state.lock === 'none' && state.isRecording && state.isVisible) return { state: { ...state, lock: 'asking' }, effect: 'ask' }
  return { state, effect: null }
}

function apply(state: ScreenWake, event: ScreenWakeEvent): ScreenWake {
  switch (event) {
    case 'shown':
      return { ...state, isVisible: true, lock: state.lock === 'refused' ? 'none' : state.lock }
    case 'hidden':
      return { ...state, isVisible: false }
    case 'granted':
      return { ...state, lock: 'held' }
    case 'refused':
      return { ...state, lock: 'refused' }
    case 'lost':
      return { ...state, lock: state.lock === 'held' ? 'none' : state.lock }
    case 'ended':
      return { ...state, isRecording: false }
  }
}

export function startScreenWake(isVisible: boolean): ScreenWakeStep {
  return settle({ isRecording: true, isVisible, lock: 'none' })
}

export function stepScreenWake(state: ScreenWake, event: ScreenWakeEvent): ScreenWakeStep {
  return settle(apply(state, event))
}
