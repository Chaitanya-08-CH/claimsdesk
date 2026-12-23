import {
  keepPreviousData,
  MutationCache,
  QueryCache,
  QueryClient,
  queryOptions,
  useMutation,
  useQueryClient,
} from '@tanstack/react-query';
import { api, unwrap, unwrapWithResponse, type Schemas } from './client.ts';
import { ApiError } from './errors.ts';

const PAGE_SIZE = 25;
const ME = ['me'] as const;

/** Any 401 means the session is over, so the app goes back to sign-in. */
export function createQueryClient(): QueryClient {
  const onError = (error: Error) => {
    if (error instanceof ApiError && error.status === 401 && error.code === 'not_signed_in') {
      client.setQueryData(ME, null);
    }
  };
  const client: QueryClient = new QueryClient({
    queryCache: new QueryCache({ onError }),
    mutationCache: new MutationCache({ onError }),
    defaultOptions: {
      queries: {
        staleTime: 5_000,
        retry: (count, error) =>
          count < 1 && error instanceof ApiError && (error.status === 0 || error.status >= 500),
      },
    },
  });
  return client;
}

export const meQuery = queryOptions({
  queryKey: ME,
  staleTime: Infinity,
  queryFn: async (): Promise<Schemas['MeResponse'] | null> => {
    try {
      return await unwrap(api.GET('/api/v1/auth/me'));
    } catch (error) {
      if (error instanceof ApiError && error.status === 401) return null;
      throw error;
    }
  },
});

export interface ClaimFilters {
  status?: string;
  type?: string;
  assignedTo?: string;
  search?: string;
  sort?: string;
  page: number;
}

export const claimsQuery = (filters: ClaimFilters) =>
  queryOptions({
    queryKey: ['claims', filters],
    placeholderData: keepPreviousData,
    queryFn: ({ signal }) =>
      unwrap(
        api.GET('/api/v1/claims', {
          params: { query: { ...filters, pageSize: PAGE_SIZE } },
          signal,
        }),
      ),
  });

export interface ClaimWithTag {
  claim: Schemas['ClaimDetail'];
  etag: string;
}

const readClaim = async (
  call: Parameters<typeof unwrapWithResponse<Schemas['ClaimDetail']>>[0],
): Promise<ClaimWithTag> => {
  const { data, response } = await unwrapWithResponse(call);
  return { claim: data, etag: response.headers.get('ETag') ?? '' };
};

export const claimQuery = (id: string) =>
  queryOptions({
    queryKey: ['claim', id],
    queryFn: ({ signal }) =>
      readClaim(api.GET('/api/v1/claims/{id}', { params: { path: { id } }, signal })),
  });

export const notesQuery = (id: string) =>
  queryOptions({
    queryKey: ['claim', id, 'notes'],
    queryFn: ({ signal }) =>
      unwrap(api.GET('/api/v1/claims/{id}/notes', { params: { path: { id } }, signal })),
  });

export const eventsQuery = (id: string) =>
  queryOptions({
    queryKey: ['claim', id, 'events'],
    queryFn: ({ signal }) =>
      unwrap(api.GET('/api/v1/claims/{id}/events', { params: { path: { id } }, signal })),
  });

export const policiesQuery = (search: string) =>
  queryOptions({
    queryKey: ['policies', search],
    enabled: search.length >= 2,
    placeholderData: keepPreviousData,
    queryFn: ({ signal }) =>
      unwrap(api.GET('/api/v1/policies', { params: { query: { search } }, signal })),
  });

export const approvalsQuery = (page: number) =>
  queryOptions({
    queryKey: ['approvals', page],
    placeholderData: keepPreviousData,
    queryFn: ({ signal }) =>
      unwrap(
        api.GET('/api/v1/payments', {
          params: { query: { status: 'PendingApproval', page, pageSize: PAGE_SIZE } },
          signal,
        }),
      ),
  });

export const overviewQuery = queryOptions({
  queryKey: ['overview'],
  queryFn: ({ signal }) => unwrap(api.GET('/api/v1/overview', { signal })),
});

export const adjustersQuery = queryOptions({
  queryKey: ['adjusters'],
  queryFn: ({ signal }) => unwrap(api.GET('/api/v1/adjusters', { signal })),
});

export const usersQuery = (page: number) =>
  queryOptions({
    queryKey: ['users', page],
    placeholderData: keepPreviousData,
    queryFn: ({ signal }) =>
      unwrap(
        api.GET('/api/v1/users', { params: { query: { page, pageSize: PAGE_SIZE } }, signal }),
      ),
  });

/** A change can affect lists, counts and history, so everything except the session is refreshed. */
export function useChange<TInput, TOutput>(change: (input: TInput) => Promise<TOutput>) {
  const client = useQueryClient();
  return useMutation({
    mutationFn: change,
    onSuccess: () => {
      void client.invalidateQueries({ predicate: (query) => query.queryKey[0] !== ME[0] });
    },
  });
}

export type ClaimAction =
  | { kind: 'start' }
  | { kind: 'settle' }
  | { kind: 'deny'; reason: string }
  | { kind: 'reopen'; reason: string }
  | { kind: 'assign'; userId: string };

/** Sends a claim change with the version the person was looking at. */
export function changeClaim(id: string, etag: string, action: ClaimAction): Promise<ClaimWithTag> {
  const params = { path: { id }, header: { 'If-Match': etag } };
  switch (action.kind) {
    case 'start':
      return readClaim(api.POST('/api/v1/claims/{id}/start', { params }));
    case 'settle':
      return readClaim(api.POST('/api/v1/claims/{id}/settle', { params }));
    case 'deny':
      return readClaim(
        api.POST('/api/v1/claims/{id}/deny', { params, body: { reason: action.reason } }),
      );
    case 'reopen':
      return readClaim(
        api.POST('/api/v1/claims/{id}/reopen', { params, body: { reason: action.reason } }),
      );
    case 'assign':
      return readClaim(
        api.PUT('/api/v1/claims/{id}/assignee', { params, body: { userId: action.userId } }),
      );
  }
}
