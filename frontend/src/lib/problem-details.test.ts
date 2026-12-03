import { describe, expect, it } from 'vitest'

import {
  ProblemDetailsError,
  faultTraceIdOf,
  STALE_VERSION_PROBLEM_TYPE,
  isProblemDetails,
  isProblemDetailsError,
  isStaleVersionError,
  validationErrorsOf,
} from '@/lib/problem-details'

const problem = {
  type: 'https://tools.ietf.org/html/rfc9110#section-15.5.5',
  title: 'The resource was not found.',
  status: 404,
  detail: 'Tenant was not found.',
  traceId: '00-abc-def-00',
}

describe('isProblemDetails', () => {
  it('accepts a body with a type, a title, and a status', () => {
    expect(isProblemDetails(problem)).toBe(true)
  })

  it.each([
    ['no type', { title: problem.title, status: 404 }],
    ['only a detail', { detail: problem.detail, status: 422 }],
  ])('accepts a body with %s, because RFC 7807 does not require a type', (_, body) => {
    expect(isProblemDetails(body)).toBe(true)
  })

  it.each([
    ['null', null],
    ['a string', 'Not Found'],
    ['a body with no status', { type: problem.type, title: problem.title }],
    ['a body with a text status', { ...problem, status: '404' }],
    ['a body with only a status', { status: 404 }],
  ])('rejects %s', (_, body) => {
    expect(isProblemDetails(body)).toBe(false)
  })
})

describe('ProblemDetailsError', () => {
  it('gives the members of the problem', () => {
    const error = new ProblemDetailsError(problem)

    expect(error.name).toBe('ProblemDetailsError')
    expect(error.status).toBe(404)
    expect(error.title).toBe('The resource was not found.')
    expect(error.detail).toBe('Tenant was not found.')
    expect(error.traceId).toBe('00-abc-def-00')
    expect(isProblemDetailsError(error)).toBe(true)
    expect(isProblemDetailsError(new Error('x'))).toBe(false)
  })

  it('uses the detail as the message', () => {
    const error = new ProblemDetailsError(problem)

    expect(error.message).toBe('Tenant was not found.')
    expect(error.displayMessage).toBe('Tenant was not found.')
  })

  it('uses the title when the problem has no detail', () => {
    const error = new ProblemDetailsError({ ...problem, detail: null })

    expect(error.message).toBe('The resource was not found.')
    expect(error.displayMessage).toBe('The resource was not found.')
  })

  it('uses a default display message when the problem has no detail and no title', () => {
    const error = new ProblemDetailsError({ type: problem.type, status: 500 })

    expect(error.displayMessage).toBe('An error occurred')
  })
})

describe('isStaleVersionError', () => {
  it('is true for the stale-version problem type', () => {
    expect(isStaleVersionError(new ProblemDetailsError({ type: STALE_VERSION_PROBLEM_TYPE, title: 'Conflict', status: 409 }))).toBe(true)
  })

  it('is false for another 409, such as a duplicate value', () => {
    const duplicate = new ProblemDetailsError({ type: 'https://tools.ietf.org/html/rfc9110#section-15.5.10', title: 'Conflict', status: 409 })

    expect(isStaleVersionError(duplicate)).toBe(false)
    expect(isStaleVersionError(new Error('x'))).toBe(false)
  })
})

describe('validationErrorsOf', () => {
  it('gives the messages of each field of a validation problem', () => {
    const error = new ProblemDetailsError({ ...problem, status: 422, errors: { title: ['Please provide a title.'] } })

    expect(validationErrorsOf(error)).toEqual({ title: ['Please provide a title.'] })
  })

  it('drops a field whose messages are not a list of text', () => {
    const error = new ProblemDetailsError({ ...problem, status: 422, errors: { title: ['Please provide a title.'], capacity: 3 } })

    expect(validationErrorsOf(error)).toEqual({ title: ['Please provide a title.'] })
  })

  it('gives no messages for a problem without errors or for another error', () => {
    expect(validationErrorsOf(new ProblemDetailsError(problem))).toEqual({})
    expect(validationErrorsOf(new ProblemDetailsError({ ...problem, errors: 'not a map' }))).toEqual({})
    expect(validationErrorsOf(new Error('x'))).toEqual({})
  })
})

describe('faultTraceIdOf', () => {
  const traceId = '4bf92f3577b34da6a3ce929d0e0e4736'
  const fault = (status: number, id = `00-${traceId}-00f067aa0ba902b7-01`) => new ProblemDetailsError({ ...problem, status, traceId: id })

  it.each([500, 503, 507])('gives the trace id of a %i, which the operator finds in the logs', (status) => {
    expect(faultTraceIdOf(fault(status))).toBe(traceId)
  })

  it.each([400, 404, 409, 422, 429])('gives none for a refusal (%i), which the person can act on', (status) => {
    expect(faultTraceIdOf(fault(status))).toBeNull()
  })

  it.each([
    ['no trace id', undefined],
    ['a request id of the host', '0HNA1B2C3D4E5:00000001'],
  ])('gives none for a body with %s', (_, id) => {
    expect(faultTraceIdOf(new ProblemDetailsError({ ...problem, status: 500, traceId: id }))).toBeNull()
  })

  it('gives none for an error that is not a problem', () => {
    expect(faultTraceIdOf(new Error('The Server did not answer.'))).toBeNull()
  })
})
