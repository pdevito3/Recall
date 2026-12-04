export function FieldMessage({ id, message }: { id: string; message?: string }) {
  if (!message) return null
  return (
    <p id={id} className="text-sm text-destructive wrap-anywhere">
      {message}
    </p>
  )
}
