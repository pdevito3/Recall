const excerptLength = 40

/** The start of a Life detail, so that a button that names it does not read up to 500 characters to a screen reader. */
export function excerptOf(text: string): string {
  const characters = [...text]
  if (characters.length <= excerptLength) return text
  const head = characters.slice(0, excerptLength + 1).join('')
  const lastSpace = head.search(/\s\S*$/)
  const kept = lastSpace >= excerptLength / 2 ? head.slice(0, lastSpace) : characters.slice(0, excerptLength).join('')
  return `${kept.trimEnd()}…`
}
