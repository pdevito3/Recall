import type { LifeDetailDto } from '@/api/generated/models/types/life-detail-dto'
import type { LifeDetailProposalDto } from '@/api/generated/models/types/life-detail-proposal-dto'
import type { ProblemDetails } from '@/lib/problem-details'
import { aProblem } from '../builders/problem-details-builder'
import type { MockRoute } from './mock-route'

export const lifeDetailsPaths = {
  list: '/api/v1/life-details',
  one: (id: string) => `/api/v1/life-details/${id}`,
  updates: '/api/v1/life-details/updates',
  accept: (id: string) => `/api/v1/life-detail-proposals/${id}/accept`,
  proposal: (id: string) => `/api/v1/life-detail-proposals/${id}`,
}

export const aLifeDetail = (id: string, text: string, version = 1): LifeDetailDto => ({ id, text, version })

/** A proposal of an update on the page. `from` names the source Session and its Journaling day, for a proposal of Cleanup. */
export const aProposal = {
  add: (id: string, text: string, from?: { sessionId: string; day: string }): LifeDetailProposalDto => ({
    id,
    kind: 'Add',
    targetId: null,
    targetText: null,
    text,
    sourceSessionId: from?.sessionId ?? null,
    sourceJournalingDay: from?.day ?? null,
  }),
  change: (id: string, target: LifeDetailDto, text: string, from?: { sessionId: string; day: string }): LifeDetailProposalDto => ({
    id,
    kind: 'Change',
    targetId: target.id,
    targetText: target.text,
    text,
    sourceSessionId: from?.sessionId ?? null,
    sourceJournalingDay: from?.day ?? null,
  }),
  remove: (id: string, target: LifeDetailDto, from?: { sessionId: string; day: string }): LifeDetailProposalDto => ({
    id,
    kind: 'Remove',
    targetId: target.id,
    targetText: target.text,
    text: null,
    sourceSessionId: from?.sessionId ?? null,
    sourceJournalingDay: from?.day ?? null,
  }),
}

export const lifeDetailsApi = {
  are(details: LifeDetailDto[], proposals: LifeDetailProposalDto[] = []): MockRoute {
    return { method: 'get', path: lifeDetailsPaths.list, status: 200, body: { details, proposals } }
  },

  oneIs(detail: LifeDetailDto): MockRoute {
    return { method: 'get', path: lifeDetailsPaths.one(detail.id), status: 200, body: detail }
  },

  adds(detail: LifeDetailDto): MockRoute {
    return { method: 'post', path: lifeDetailsPaths.list, status: 201, body: detail }
  },

  addRefuses(message: string): MockRoute {
    return { method: 'post', path: lifeDetailsPaths.list, status: 422, body: aProblem().invalid({ text: [message] }).build() }
  },

  updates(detail: LifeDetailDto): MockRoute {
    return { method: 'put', path: lifeDetailsPaths.one(detail.id), status: 200, body: detail }
  },

  updateIsStale(id: string): MockRoute {
    return { method: 'put', path: lifeDetailsPaths.one(id), status: 409, body: aProblem().staleVersion().build() }
  },

  deletes(id: string): MockRoute {
    return { method: 'delete', path: lifeDetailsPaths.one(id), status: 204 }
  },

  proposes(proposals: LifeDetailProposalDto[]): MockRoute {
    return { method: 'post', path: lifeDetailsPaths.updates, status: 200, body: { proposals } }
  },

  /** The 422 of an update, such as with no active model provider (LD-6). */
  updateIsRefused(message: string): MockRoute {
    return { method: 'post', path: lifeDetailsPaths.updates, status: 422, body: aProblem().invalid({ words: [message] }).build() }
  },

  accepts(id: string): MockRoute {
    return { method: 'post', path: lifeDetailsPaths.accept(id), status: 204 }
  },

  rejects(id: string): MockRoute {
    return { method: 'delete', path: lifeDetailsPaths.proposal(id), status: 204 }
  },

  failsWith(problem: { build(): ProblemDetails }): MockRoute {
    const body = problem.build()
    return { method: 'get', path: lifeDetailsPaths.list, status: body.status ?? 500, body }
  },
}

/** The message of the Server for an update with no active model provider. */
export const noModelProviderMessage =
  'No model provider is active, so Recall cannot read your update. Ask an Admin to connect a model provider, pick a model, and make it active.'
