export const LifeDetailKeys = {
  all: ['life-details'] as const,
  overview: () => [...LifeDetailKeys.all, 'overview'] as const,
  details: () => [...LifeDetailKeys.all, 'detail'] as const,
  detail: (id: string) => [...LifeDetailKeys.details(), id] as const,
}
