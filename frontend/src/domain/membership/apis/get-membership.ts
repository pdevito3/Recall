import { useQuery } from '@tanstack/react-query'

import { getUserByIdentifier } from '@/api/generated/users/clients/get-user-by-identifier'
import type { UserDto } from '@/api/generated/models/types/user-dto'
import { authUserQuery } from '@/domain/auth/apis/get-user'
import { isProblemDetails, isProblemDetailsError, ProblemDetailsError } from '@/lib/problem-details'

import { MembershipKeys } from './membership.keys'

/** The state of the signed-in person's user record on the Server. A user record means a tenant. */
export type Membership =
  | { status: 'loading' }
  | { status: 'error'; message: string; retry?: () => void }
  | { status: 'member'; user: UserDto }

async function findUser(identifier: string, signal: AbortSignal): Promise<UserDto> {
  // The pages show the failure, so a toast would say it twice.
  const result = await getUserByIdentifier({
    path: { identifier },
    throwOnError: false,
    signal,
    options: { suppressErrorToast: true },
  })
  if (result.status === 200) return result.data
  throw isProblemDetails(result.error)
    ? new ProblemDetailsError(result.error)
    : new Error(`The membership check failed with status ${result.status}.`)
}

/** A refusal of the Server, such as a 404 for a user with no user record, does not change on an immediate retry. */
const isRefusal = (error: unknown): error is ProblemDetailsError =>
  isProblemDetailsError(error) && (error.status ?? 500) < 500

const CHECK_FAILED = 'We could not check your account.'

export function useMembership(): Membership {
  const session = useQuery(authUserQuery)
  const identifier = session.data?.sub
  const user = useQuery({
    queryKey: MembershipKeys.of(identifier ?? ''),
    queryFn: ({ signal }) => findUser(identifier!, signal),
    enabled: !!identifier,
    // The sidebar and many pages read it, so a page change does not ask again. A role change by the caller refreshes it at
    // once (`refreshCallerMembership`). A role change by another person shows when the tab gets the focus again.
    staleTime: 60_000,
    refetchOnWindowFocus: true,
    retry: (failureCount, error) => !isRefusal(error) && failureCount < 1,
  })

  // A failed refetch keeps the data of the last answer, and that answer is still good to show.
  if (session.data === undefined) {
    return session.isError
      ? { status: 'error', message: CHECK_FAILED, retry: () => void session.refetch() }
      : { status: 'loading' }
  }
  if (!identifier) return { status: 'error', message: CHECK_FAILED }
  if (user.data === undefined) {
    if (!user.isError) return { status: 'loading' }
    return isRefusal(user.error)
      ? { status: 'error', message: user.error.displayMessage }
      : { status: 'error', message: CHECK_FAILED, retry: () => void user.refetch() }
  }
  return { status: 'member', user: user.data }
}

/** Whether the signed-in person can read the users of the install. `undefined` while the membership loads. A failed check counts as no. */
export function useCanReadUsers(): boolean | undefined {
  const membership = useMembership()
  if (membership.status === 'loading') return undefined
  return membership.status === 'member' && membership.user.permissions.includes('read_users')
}

/** Whether the signed-in person can manage the login providers of the install. `undefined` while the membership loads. A failed check counts as no. */
export function useCanManageUserAccess(): boolean | undefined {
  const membership = useMembership()
  if (membership.status === 'loading') return undefined
  return membership.status === 'member' && membership.user.permissions.includes('manage_user_access')
}

/** Whether the signed-in person can manage the model providers. `undefined` while the membership loads. A failed check counts as no. */
export function useCanManageModelProviders(): boolean | undefined {
  const membership = useMembership()
  if (membership.status === 'loading') return undefined
  return membership.status === 'member' && membership.user.permissions.includes('manage_model_providers')
}
