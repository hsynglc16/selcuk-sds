// src/__tests__/bolognaImportPage.test.tsx
import React from 'react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import type {
  BolognaImportDetailDto,
  BolognaImportItemDto,
  BolognaImportSummaryDto,
  ItemDecisionRequest,
} from '../types';

const api = vi.hoisted(() => ({
  get: vi.fn(),
  current: vi.fn(),
  fetchDetails: vi.fn(),
  decide: vi.fn(),
  apply: vi.fn(),
  discard: vi.fn(),
  skipFailed: vi.fn(),
  start: vi.fn(),
}));

vi.mock('../api/client', () => ({
  bolognaImportsApi: api,
  // Pass the server message through so tests can assert it.
  extractErrorMessage: (err: unknown, fallback = 'hata') =>
    (err as { response?: { data?: { message?: string } } })?.response?.data?.message ?? fallback,
}));

// AppLayout needs auth context; the page logic does not.
vi.mock('../components/AppLayout', () => ({
  AppLayout: ({ children }: { children: React.ReactNode }) => <div>{children}</div>,
}));

import { BolognaImportPage } from '../pages/BolognaImportPage';

const summary = (over: Partial<BolognaImportSummaryDto> = {}): BolognaImportSummaryDto => ({
  id: 5,
  departmentId: 3,
  status: 'Ready',
  startedAt: '2026-12-08T10:00:00Z',
  startedByFullName: 'Test Kullanıcı',
  totalItems: 4,
  pendingDetails: 0,
  failedDetails: 0,
  ...over,
});

const item = (id: number, over: Partial<BolognaImportItemDto> = {}): BolognaImportItemDto => ({
  id,
  changeKind: 'New',
  detailStatus: 'Fetched',
  decision: 'Pending',
  isBlocked: false,
  outcomesChanged: false,
  incoming: {
    courseCode: `C${id}`,
    courseName: `Ders ${id}`,
    semester: 1,
    ects: 5,
    courseType: 'Compulsory',
    theoryHours: 3,
    practiceHours: 0,
    isActiveInCatalog: true,
  },
  currentOutcomes: [],
  incomingOutcomes: [],
  ...over,
});

const deferred = <T,>() => {
  let resolve!: (value: T) => void;
  const promise = new Promise<T>((r) => {
    resolve = r;
  });
  return { promise, resolve };
};

const conflict = (message: string) => ({ isAxiosError: true, response: { status: 409, data: { message } } });

const renderPage = (detail: BolognaImportDetailDto, mockGet = true, strict = false) => {
  if (mockGet) api.get.mockResolvedValue(detail);
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const tree = (
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={[`/department/bologna-imports/${detail.summary.id}`]}>
        <Routes>
          <Route path="/department/bologna-imports/:batchId" element={<BolognaImportPage />} />
          <Route path="/department" element={<div>Bölüm paneli</div>} />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>
  );
  return render(strict ? <React.StrictMode>{tree}</React.StrictMode> : tree);
};

const flush = () => new Promise((r) => setTimeout(r, 20));

afterEach(() => vi.resetAllMocks());

describe('BolognaImportPage', () => {
  it('renders tabs with counts and the apply button for a Ready batch', async () => {
    renderPage({
      summary: summary(),
      items: [
        item(1, { decision: 'Approved' }),
        item(2),
        item(3, { changeKind: 'Changed', current: item(3).incoming, decision: 'Approved' }),
        item(4, { changeKind: 'Unchanged' }),
      ],
    });

    expect(await screen.findByRole('tab', { name: 'Yeni (2)' })).toBeInTheDocument();
    expect(screen.getByRole('tab', { name: 'Değişen (1)' })).toBeInTheDocument();
    expect(screen.getByRole('tab', { name: 'Kaldırılan (0)' })).toBeInTheDocument();
    expect(screen.getByRole('tab', { name: 'Değişmeyen (1)' })).toBeInTheDocument();
    expect(await screen.findByRole('button', { name: 'Uygula (2 onaylı)' })).toBeEnabled();
    expect(screen.getByRole('tabpanel')).toHaveAttribute('aria-labelledby', 'bologna-tab-New');
    expect(api.fetchDetails).not.toHaveBeenCalled();
  });

  it('moves between tabs with the arrow keys (roving tabindex)', async () => {
    renderPage({ summary: summary(), items: [item(1)] });
    const newTab = await screen.findByRole('tab', { name: 'Yeni (1)' });
    expect(newTab).toHaveAttribute('tabindex', '0');
    fireEvent.keyDown(newTab, { key: 'ArrowRight' });
    const changed = screen.getByRole('tab', { name: 'Değişen (0)' });
    expect(changed).toHaveAttribute('aria-selected', 'true');
    expect(changed).toHaveAttribute('tabindex', '0');
    expect(newTab).toHaveAttribute('tabindex', '-1');
    fireEvent.keyDown(changed, { key: 'ArrowLeft' });
    fireEvent.keyDown(screen.getByRole('tab', { name: 'Yeni (1)' }), { key: 'ArrowLeft' });
    expect(screen.getByRole('tab', { name: 'Değişmeyen (0)' })).toHaveAttribute('aria-selected', 'true');
  });

  it('shows retry and skip-failed buttons when only failed rows remain', async () => {
    renderPage({
      summary: summary({ status: 'Fetching', pendingDetails: 0, failedDetails: 2 }),
      items: [item(1, { detailStatus: 'Failed' }), item(2, { detailStatus: 'Failed' }), item(3), item(4)],
    });

    expect(await screen.findByRole('button', { name: /Başarısız olanları tekrar dene/ })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Başarısız olanları dışarıda bırakıp devam et' })).toBeInTheDocument();
    expect(screen.getByText(/2 \/ 4 ders/)).toBeInTheDocument();
    const bar = screen.getByRole('progressbar');
    expect(bar).toHaveAttribute('aria-valuenow', '2');
    expect(bar).toHaveAttribute('aria-valuemax', '4');
    expect(screen.queryByRole('tab')).not.toBeInTheDocument();
    await flush();
    // Failed-only does not auto-start the fetch loop.
    expect(api.fetchDetails).not.toHaveBeenCalled();
  });

  it('skip-failed calls the endpoint and reloads the batch', async () => {
    renderPage({
      summary: summary({ status: 'Fetching', pendingDetails: 0, failedDetails: 1 }),
      items: [item(1, { detailStatus: 'Failed' })],
    });
    api.skipFailed.mockResolvedValue(1);
    fireEvent.click(await screen.findByRole('button', { name: 'Başarısız olanları dışarıda bırakıp devam et' }));
    await waitFor(() => expect(api.skipFailed).toHaveBeenCalledWith(5));
    await waitFor(() => expect(api.get).toHaveBeenCalledTimes(2));
  });

  it('auto-starts the loop on a Fetching batch and stops when the batch is Ready', async () => {
    const fetchingDetail = {
      summary: summary({ status: 'Fetching', pendingDetails: 4 }),
      items: [item(1, { detailStatus: 'Pending' })],
    };
    const readyDetail = { summary: summary(), items: [item(1)] };
    api.fetchDetails.mockResolvedValue({ fetched: 2, failed: 0, remaining: 2, status: 'Fetching' });
    api.current
      .mockResolvedValueOnce(summary({ status: 'Fetching', pendingDetails: 2 }))
      .mockResolvedValueOnce(summary({ status: 'Ready', pendingDetails: 0 }));
    api.get.mockResolvedValueOnce(fetchingDetail).mockResolvedValue(readyDetail);
    // StrictMode guards against a double-started loop (exactly two fetch rounds below).
    renderPage(fetchingDetail, false, true);

    expect(await screen.findByRole('tab', { name: 'Yeni (1)' })).toBeInTheDocument();
    expect(api.fetchDetails).toHaveBeenCalledTimes(2);
    expect(api.fetchDetails).toHaveBeenCalledWith(5, 10);
    expect(api.current).toHaveBeenCalledWith(3);
  });

  it('hides the comparison until the detail matches the Ready summary', async () => {
    const fetchingDetail = {
      summary: summary({ status: 'Fetching', pendingDetails: 4 }),
      items: [item(1, { detailStatus: 'Pending' })],
    };
    const readyDetail = { summary: summary(), items: [item(1, { decision: 'Approved' })] };
    const reload = deferred<BolognaImportDetailDto>();
    api.fetchDetails.mockResolvedValue({ fetched: 4, failed: 0, remaining: 0, status: 'Ready' });
    api.current.mockResolvedValue(summary({ status: 'Ready', pendingDetails: 0 }));
    api.get.mockResolvedValueOnce(fetchingDetail).mockReturnValueOnce(reload.promise);
    renderPage(fetchingDetail, false);

    await waitFor(() => expect(api.get).toHaveBeenCalledTimes(2));
    await flush();
    expect(screen.queryByRole('tab')).toBeNull();
    expect(screen.queryByRole('button', { name: /^Uygula/ })).toBeNull();

    reload.resolve(readyDetail);
    expect(await screen.findByRole('tab', { name: 'Yeni (1)' })).toBeInTheDocument();
    expect(await screen.findByRole('button', { name: 'Uygula (1 onaylı)' })).toBeEnabled();
  });

  it('stops after two rounds without progress and offers to continue', async () => {
    const stuck = summary({ status: 'Fetching', pendingDetails: 4 });
    api.fetchDetails.mockResolvedValue({ fetched: 0, failed: 0, remaining: 4, status: 'Fetching' });
    api.current.mockResolvedValue(stuck);
    renderPage({ summary: stuck, items: [item(1, { detailStatus: 'Pending' })] });

    expect(await screen.findByRole('button', { name: /Devam et/ })).toBeInTheDocument();
    await flush();
    expect(api.fetchDetails).toHaveBeenCalledTimes(2);
  });

  it('stops calling fetch-details after unmount', async () => {
    const pending = deferred<unknown>();
    api.fetchDetails.mockReturnValue(pending.promise);
    api.current.mockResolvedValue(summary({ status: 'Fetching', pendingDetails: 3 }));
    const view = renderPage({
      summary: summary({ status: 'Fetching', pendingDetails: 4 }),
      items: [item(1, { detailStatus: 'Pending' })],
    });
    await waitFor(() => expect(api.fetchDetails).toHaveBeenCalled());
    const callsBefore = api.fetchDetails.mock.calls.length;
    view.unmount();
    pending.resolve({});
    await flush();
    expect(api.fetchDetails).toHaveBeenCalledTimes(callsBefore);
    expect(api.current).not.toHaveBeenCalled();
  });

  it('İptal during fetching stops the loop and discards the batch', async () => {
    const pending = deferred<unknown>();
    api.fetchDetails.mockReturnValue(pending.promise);
    api.current.mockResolvedValue(summary({ status: 'Fetching', pendingDetails: 3 }));
    api.discard.mockResolvedValue(5);
    renderPage({
      summary: summary({ status: 'Fetching', pendingDetails: 4 }),
      items: [item(1, { detailStatus: 'Pending' })],
    });
    await waitFor(() => expect(api.fetchDetails).toHaveBeenCalled());
    const callsBefore = api.fetchDetails.mock.calls.length;
    fireEvent.click(screen.getByRole('button', { name: 'İptal' }));
    pending.resolve({});
    await waitFor(() => expect(api.discard).toHaveBeenCalledWith(5));
    expect(await screen.findByText('Bölüm paneli')).toBeInTheDocument();
    await flush();
    expect(api.fetchDetails).toHaveBeenCalledTimes(callsBefore);
    expect(api.current).not.toHaveBeenCalled();
  });

  it('sends decisions in chunks of 500 and never includes Unchanged or blocked rows', async () => {
    const items = [
      ...Array.from({ length: 501 }, (_, i) => item(i + 1)),
      item(1001, { changeKind: 'Unchanged' }),
      item(1002, { changeKind: 'Changed', isBlocked: true, warning: 'Engelli' }),
    ];
    api.decide.mockResolvedValue(1);
    api.apply.mockResolvedValue({
      created: 0,
      updated: 0,
      deactivated: 0,
      rejected: 501,
      outcomeSetsCreated: 0,
      draftOfferingsMoved: 0,
    });
    renderPage({ summary: summary({ totalItems: items.length }), items });

    fireEvent.click(await screen.findByRole('button', { name: 'Uygula (0 onaylı)' }));
    fireEvent.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Uygula' }));

    await waitFor(() => expect(api.apply).toHaveBeenCalledWith(5));
    expect(api.decide).toHaveBeenCalledTimes(2);
    const first = api.decide.mock.calls[0][1] as ItemDecisionRequest[];
    const second = api.decide.mock.calls[1][1] as ItemDecisionRequest[];
    expect(first).toHaveLength(500);
    expect(second).toHaveLength(1);
    const ids = [...first, ...second].map((d) => d.itemId);
    expect(ids).not.toContain(1001);
    expect(ids).not.toContain(1002);
    expect(api.decide.mock.invocationCallOrder[1]).toBeLessThan(api.apply.mock.invocationCallOrder[0]);
    expect(await screen.findByText(/Uygulandı:/)).toBeInTheDocument();
  });

  it('shows the server message on a 409 from apply and reloads the batch', async () => {
    api.decide.mockResolvedValue(1);
    api.apply.mockRejectedValue(conflict('Bu aktarım zaten uygulanmış.'));
    renderPage({ summary: summary(), items: [item(1, { decision: 'Approved' })] });

    fireEvent.click(await screen.findByRole('button', { name: 'Uygula (1 onaylı)' }));
    fireEvent.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Uygula' }));

    expect(await screen.findByText('Bu aktarım zaten uygulanmış.')).toBeInTheDocument();
    await waitFor(() => expect(api.get).toHaveBeenCalledTimes(2));
  });

  it('bulk approve/reject affects only the active tab', async () => {
    api.decide.mockResolvedValue(1);
    api.apply.mockResolvedValue({
      created: 2,
      updated: 0,
      deactivated: 0,
      rejected: 1,
      outcomeSetsCreated: 0,
      draftOfferingsMoved: 0,
    });
    renderPage({
      summary: summary(),
      items: [item(1), item(2), item(3, { changeKind: 'Changed', current: item(3).incoming, decision: 'Approved' })],
    });

    fireEvent.click(await screen.findByRole('button', { name: 'Tümünü onayla' }));
    expect(screen.getByRole('button', { name: 'Uygula (3 onaylı)' })).toBeInTheDocument();
    fireEvent.click(screen.getByRole('tab', { name: 'Değişen (1)' }));
    fireEvent.click(screen.getByRole('button', { name: 'Tümünü reddet' }));
    fireEvent.click(screen.getByRole('button', { name: 'Uygula (2 onaylı)' }));
    fireEvent.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Uygula' }));

    await waitFor(() => expect(api.apply).toHaveBeenCalled());
    expect(api.decide.mock.calls[0][1]).toEqual([
      { itemId: 1, decision: 'Approved' },
      { itemId: 2, decision: 'Approved' },
      { itemId: 3, decision: 'Rejected' },
    ]);
  });
});
