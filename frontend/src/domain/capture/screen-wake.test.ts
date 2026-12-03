import { describe, expect, it } from 'vitest'

import { startScreenWake, stepScreenWake, type ScreenWakeEffect, type ScreenWakeEvent } from './screen-wake'

/** Runs the events from the start of a recording, and answers what the tab asked of the browser after each one. */
function effectsOf(isVisibleAtStart: boolean, events: ScreenWakeEvent[]): ScreenWakeEffect[] {
  let step = startScreenWake(isVisibleAtStart)
  const effects = [step.effect]
  for (const event of events) {
    step = stepScreenWake(step.state, event)
    effects.push(step.effect)
  }
  return effects
}

describe('@REC-33 the screen of a phone that records', () => {
  it('stays on from the start of the recording, and may sleep when the recording ends', () => {
    expect(effectsOf(true, ['granted', 'ended'])).toEqual(['ask', null, 'release'])
  })

  it('stays on again when the page shows after the browser took the lock from the hidden page', () => {
    expect(effectsOf(true, ['granted', 'hidden', 'released', 'shown'])).toEqual(['ask', null, null, null, 'ask'])
  })

  it('stays on again when the browser takes the lock away only after the page shows', () => {
    expect(effectsOf(true, ['granted', 'hidden', 'shown', 'released'])).toEqual(['ask', null, null, null, 'ask'])
  })

  it('is not asked for again while the page stays hidden', () => {
    expect(effectsOf(true, ['granted', 'hidden', 'released', 'hidden'])).toEqual(['ask', null, null, null, null])
  })

  it('is asked for once the page shows, when the recording starts in a hidden page', () => {
    expect(effectsOf(false, ['shown'])).toEqual([null, 'ask'])
  })

  it('is not asked for again after a refusal until the page shows again', () => {
    expect(effectsOf(true, ['refused', 'hidden', 'shown'])).toEqual(['ask', null, null, 'ask'])
  })

  it('is asked for once while the browser has not answered, also when the page shows again', () => {
    expect(effectsOf(true, ['hidden', 'shown'])).toEqual(['ask', null, null])
  })

  it('may sleep at once when the browser grants the lock after the recording ended', () => {
    expect(effectsOf(true, ['ended', 'granted'])).toEqual(['ask', null, 'release'])
  })

  it('is not asked for after the recording ends, also when the page shows again', () => {
    expect(effectsOf(true, ['granted', 'ended', 'released', 'hidden', 'shown'])).toEqual(['ask', null, 'release', null, null, null])
  })
})
