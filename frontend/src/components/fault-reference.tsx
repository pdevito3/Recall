import { useRef } from 'react'
import { Copy01Icon } from '@hugeicons/core-free-icons'
import { HugeiconsIcon } from '@hugeicons/react'

import { Notification } from '@/components/notification'
import { Button } from '@/components/ui/button'
import { copyToClipboard } from '@/lib/copy-to-clipboard'
import { cn } from '@/lib/utils'

interface FaultReferenceProps {
  traceId: string
  className?: string
}

/**
 * The reference of a fault of the Server, for the person who runs Recall. It shows the first 8 characters of the trace
 * id, which a person can read out, and the copy takes the whole trace id, which the logs and the spans hold.
 */
export function FaultReference({ traceId, className }: FaultReferenceProps) {
  const referenceRef = useRef<HTMLElement>(null)

  const handleCopy = async () => {
    try {
      await copyToClipboard(traceId)
      Notification.success('Reference copied')
    } catch {
      if (referenceRef.current) window.getSelection()?.selectAllChildren(referenceRef.current)
      Notification.error('The browser did not copy the reference. Recall selected it, so copy it by hand.')
    }
  }

  return (
    <div role="group" aria-label="Reference" className={cn('flex items-center gap-1 text-xs', className)}>
      <span>
        Reference <code ref={referenceRef} className="font-mono select-all">{traceId.slice(0, 8)}</code>
      </span>
      {/* The button keeps its size on a phone, so the line stays short, and its tap area grows to 44 px. */}
      <Button
        variant="ghost"
        size="xs"
        aria-label="Copy the reference"
        className="-my-1 text-current hover:text-foreground max-md:min-h-0 max-md:min-w-0 max-md:tap-area"
        onPress={() => void handleCopy()}
      >
        <HugeiconsIcon icon={Copy01Icon} data-icon="inline-start" />
        Copy
      </Button>
    </div>
  )
}
