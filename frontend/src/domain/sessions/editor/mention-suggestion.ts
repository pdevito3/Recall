import { ReactRenderer, type Editor } from '@tiptap/react'
import type { MentionOptions } from '@tiptap/extension-mention'

import { Notification } from '@/components/notification'

import { MentionList, type MentionListHandle, type MentionOption } from './mention-list'

export interface MentionSource {
  people: () => { id: string; label: string; fullName?: string | null }[]
  addPerson: (label: string) => Promise<{ id: string; label: string }>
}

const shownOptions = 8
const gapPx = 4
const edgePx = 8

export function optionsFor(people: { id: string; label: string; fullName?: string | null }[], query: string): MentionOption[] {
  const wanted = query.trim().toLowerCase()
  const matches = people.filter((person) => person.label.toLowerCase().includes(wanted)).slice(0, shownOptions)
  const options: MentionOption[] = matches.map((person) => ({ kind: 'person', personId: person.id, label: person.label, fullName: person.fullName }))
  const hasExactMatch = people.some((person) => person.label.toLowerCase() === wanted)
  return wanted && !hasExactMatch ? [...options, { kind: 'create', label: query.trim() }] : options
}

function place(popup: HTMLElement, caret: DOMRect | null | undefined) {
  if (!caret) return
  // The on-screen keyboard of a phone covers the bottom of the layout viewport, and only the visual viewport knows it.
  const viewport = window.visualViewport
  const height = viewport?.height ?? window.innerHeight
  const width = viewport?.width ?? window.innerWidth
  const box = popup.getBoundingClientRect()
  const below = caret.bottom + gapPx
  const top = below + box.height > height - edgePx ? Math.max(edgePx, caret.top - gapPx - box.height) : below
  const left = Math.max(edgePx, Math.min(caret.left, width - box.width - edgePx))
  popup.style.top = `${top}px`
  popup.style.left = `${left}px`
}

function insertMention(editor: Editor, range: { from: number; to: number }, personId: string, label: string) {
  editor
    .chain()
    .focus()
    .insertContentAt(range, [
      { type: 'mention', attrs: { personId, label } },
      { type: 'text', text: ' ' },
    ])
    .run()
}

export function mentionSuggestion(source: MentionSource): MentionOptions<MentionOption, MentionOption>['suggestion'] {
  return {
    char: '@',
    items: ({ query }) => optionsFor(source.people(), query),
    command: ({ editor, range, props: option }) => {
      if (option.kind === 'person') {
        insertMention(editor, range, option.personId, option.label)
        return
      }
      const documentAtPick = editor.state.doc
      const adding = source.addPerson(option.label)
      void (async () => {
        let person: { id: string; label: string }
        try {
          person = await adding
        } catch {
          Notification.error(`${option.label} was not added. Your words did not change.`)
          return
        }
        const caret = editor.state.selection.from
        insertMention(editor, editor.state.doc.eq(documentAtPick) ? range : { from: caret, to: caret }, person.id, person.label)
      })()
    },
    render: () => {
      let list: ReactRenderer<MentionListHandle> | undefined
      let caret: (() => DOMRect | null) | null | undefined
      // A turn of the phone, or the on-screen keyboard, resizes the viewport while the list is open.
      const placeAgain = () => {
        if (list) place(list.element as HTMLElement, caret?.())
      }
      const close = () => {
        window.visualViewport?.removeEventListener('resize', placeAgain)
        window.removeEventListener('resize', placeAgain)
        list?.destroy()
        list?.element.remove()
        list = undefined
      }
      return {
        onStart: (props) => {
          list = new ReactRenderer(MentionList, { props, editor: props.editor })
          caret = props.clientRect
          const popup = list.element as HTMLElement
          popup.style.position = 'fixed'
          popup.style.zIndex = '50'
          document.body.append(popup)
          window.visualViewport?.addEventListener('resize', placeAgain)
          window.addEventListener('resize', placeAgain)
          placeAgain()
        },
        onUpdate: (props) => {
          list?.updateProps(props)
          caret = props.clientRect
          placeAgain()
        },
        onKeyDown: ({ event }) => {
          if (event.key === 'Escape') {
            close()
            return true
          }
          return list?.ref?.onKeyDown(event) ?? false
        },
        onExit: close,
      }
    },
  }
}
