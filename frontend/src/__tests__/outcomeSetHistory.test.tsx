// src/__tests__/outcomeSetHistory.test.tsx
import { afterEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { AxiosError, AxiosHeaders } from 'axios';
import type { LearningOutcomeSetDto } from '../types';

const api = vi.hoisted(() => ({
  listOutcomeSets: vi.fn(),
  createOutcomeSet: vi.fn(),
}));

vi.mock('../api/client', () => ({
  catalogCoursesApi: api,
  extractErrorMessage: (err: unknown, fallback = 'hata') => (err instanceof Error && err.message ? err.message : fallback),
}));

import { OutcomeSetHistory } from '../components/bologna/OutcomeSetHistory';

const sets: LearningOutcomeSetDto[] = [
  {
    id: 12,
    courseId: 7,
    versionNo: 2,
    source: 'Bologna',
    note: null,
    createdAt: '2026-12-01T10:00:00Z',
    createdByFullName: 'Bölüm Başkanı',
    outcomes: [
      { id: 101, code: 'DÖÇ1', orderNo: 1, description: 'Veri yapılarını açıklar' },
      { id: 102, code: 'DÖÇ2', orderNo: 2, description: 'Algoritma analizi yapar' },
    ],
  },
  {
    id: 11,
    courseId: 7,
    versionNo: 1,
    source: 'Manual',
    note: 'İlk sürüm',
    createdAt: '2026-11-01T10:00:00Z',
    createdByFullName: null,
    outcomes: [{ id: 90, code: 'DÖÇ1', orderNo: 1, description: 'Eski çıktı' }],
  },
];

const newClient = () =>
  new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });

const ui = (queryClient: QueryClient, courseId = 7, canEdit = true) => (
  <QueryClientProvider client={queryClient}>
    <OutcomeSetHistory courseId={courseId} canEdit={canEdit} />
  </QueryClientProvider>
);

const renderHistory = (canEdit = true, queryClient = newClient()) => ({
  queryClient,
  ...render(ui(queryClient, 7, canEdit)),
});

const conflictError = () =>
  new AxiosError('Bu ders için aynı anda başka bir çıktı sürümü oluşturuldu.', 'ERR_BAD_REQUEST', undefined, undefined, {
    status: 409,
    statusText: 'Conflict',
    data: {},
    headers: {},
    config: { headers: new AxiosHeaders() },
  });

const openEditor = async () => fireEvent.click(await screen.findByRole('button', { name: /Elle yeni sürüm/ }));

afterEach(() => {
  vi.clearAllMocks();
});

describe('OutcomeSetHistory', () => {
  it('renders every version with its label and outcomes', async () => {
    api.listOutcomeSets.mockResolvedValue(sets);
    renderHistory();

    expect(await screen.findByText('v2 · Bologna')).toBeInTheDocument();
    expect(screen.getByText('v1 · Elle')).toBeInTheDocument();
    expect(screen.getByText('Veri yapılarını açıklar')).toBeInTheDocument();
    expect(screen.getByText('Algoritma analizi yapar')).toBeInTheDocument();
    expect(screen.getByText('Eski çıktı')).toBeInTheDocument();
    expect(screen.getByText(/İlk sürüm/)).toBeInTheDocument();
    expect(api.listOutcomeSets).toHaveBeenCalledWith(7);
  });

  it('hides the manual version button when the user cannot edit', async () => {
    api.listOutcomeSets.mockResolvedValue(sets);
    renderHistory(false);

    expect(await screen.findByText('v2 · Bologna')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /Elle yeni sürüm/ })).not.toBeInTheDocument();
  });

  it('copies the latest outcomes into the editor and saves trimmed values once a note is entered', async () => {
    api.listOutcomeSets.mockResolvedValue(sets);
    api.createOutcomeSet.mockResolvedValue({ ...sets[0], id: 13, versionNo: 3, source: 'Manual' });
    renderHistory();

    fireEvent.click(await screen.findByRole('button', { name: /Elle yeni sürüm/ }));

    expect(screen.getByLabelText('Çıktı 1 kodu')).toHaveValue('DÖÇ1');
    expect(screen.getByLabelText('Çıktı 1 açıklaması')).toHaveValue('Veri yapılarını açıklar');
    expect(screen.getByLabelText('Çıktı 2 kodu')).toHaveValue('DÖÇ2');
    expect(screen.getByLabelText('Çıktı 2 açıklaması')).toHaveValue('Algoritma analizi yapar');

    const save = screen.getByRole('button', { name: 'Yeni sürümü kaydet' });
    expect(save).toBeDisabled();

    fireEvent.change(screen.getByLabelText('Çıktı 2 kodu'), { target: { value: '   ' } });
    fireEvent.change(screen.getByLabelText('Çıktı 2 açıklaması'), { target: { value: '  Algoritma karmaşıklığını hesaplar  ' } });
    expect(save).toBeDisabled();

    fireEvent.change(screen.getByLabelText('Sürüm notu (zorunlu)'), { target: { value: '  Komisyon kararı  ' } });
    expect(save).toBeEnabled();

    fireEvent.click(save);

    await waitFor(() => expect(api.createOutcomeSet).toHaveBeenCalledTimes(1));
    expect(api.createOutcomeSet).toHaveBeenCalledWith(7, {
      note: 'Komisyon kararı',
      outcomes: [
        { code: 'DÖÇ1', description: 'Veri yapılarını açıklar' },
        { code: null, description: 'Algoritma karmaşıklığını hesaplar' },
      ],
    });
    await waitFor(() => expect(screen.queryByLabelText('Çıktı 1 kodu')).not.toBeInTheDocument());
  });

  it('keeps save disabled while an outcome description is blank', async () => {
    api.listOutcomeSets.mockResolvedValue(sets);
    renderHistory();

    fireEvent.click(await screen.findByRole('button', { name: /Elle yeni sürüm/ }));
    fireEvent.change(screen.getByLabelText('Sürüm notu (zorunlu)'), { target: { value: 'Not' } });
    fireEvent.change(screen.getByLabelText('Çıktı 1 açıklaması'), { target: { value: '   ' } });

    expect(screen.getByRole('button', { name: 'Yeni sürümü kaydet' })).toBeDisabled();
  });

  it('announces a version clash and refetches the history', async () => {
    api.listOutcomeSets.mockResolvedValue(sets);
    api.createOutcomeSet.mockRejectedValue(conflictError());
    renderHistory();

    fireEvent.click(await screen.findByRole('button', { name: /Elle yeni sürüm/ }));
    fireEvent.change(screen.getByLabelText('Sürüm notu (zorunlu)'), { target: { value: 'Not' } });
    fireEvent.click(screen.getByRole('button', { name: 'Yeni sürümü kaydet' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('aynı anda başka bir çıktı sürümü');
    await waitFor(() => expect(api.listOutcomeSets).toHaveBeenCalledTimes(2));
    // The draft stays open so the user can retry on top of the newest version.
    expect(screen.getByLabelText('Sürüm notu (zorunlu)')).toHaveValue('Not');
    expect(screen.getByLabelText('Çıktı 1 açıklaması')).toHaveValue('Veri yapılarını açıklar');
  });

  it('invalidates the outcome sets and the catalog list after a successful save', async () => {
    api.listOutcomeSets.mockResolvedValue(sets);
    api.createOutcomeSet.mockResolvedValue({ ...sets[0], id: 13, versionNo: 3, source: 'Manual' });
    const queryClient = newClient();
    const invalidate = vi.spyOn(queryClient, 'invalidateQueries');
    renderHistory(true, queryClient);

    await openEditor();
    fireEvent.change(screen.getByLabelText('Sürüm notu (zorunlu)'), { target: { value: 'Not' } });
    fireEvent.click(screen.getByRole('button', { name: 'Yeni sürümü kaydet' }));

    await waitFor(() => expect(invalidate).toHaveBeenCalledWith({ queryKey: ['catalog-courses'] }));
    expect(invalidate).toHaveBeenCalledWith({ queryKey: ['outcome-sets', 7] });
  });

  it('shows an error alert when the history cannot be loaded', async () => {
    api.listOutcomeSets.mockRejectedValue(new Error('network'));
    renderHistory();

    expect(await screen.findByRole('alert')).toHaveTextContent('Öğrenme çıktısı sürümleri yüklenemedi.');
    expect(screen.queryByRole('button', { name: /Elle yeni sürüm/ })).not.toBeInTheDocument();
  });

  it('keeps the open draft when a refetch fails', async () => {
    api.listOutcomeSets.mockResolvedValueOnce(sets).mockRejectedValue(new Error('network'));
    const { queryClient } = renderHistory();

    await openEditor();
    fireEvent.change(screen.getByLabelText('Sürüm notu (zorunlu)'), { target: { value: 'Taslak not' } });
    await queryClient.refetchQueries({ queryKey: ['outcome-sets', 7] });

    expect(await screen.findByRole('alert')).toHaveTextContent('Öğrenme çıktısı sürümleri yüklenemedi.');
    expect(screen.getByText('v2 · Bologna')).toBeInTheDocument();
    expect(screen.getByLabelText('Sürüm notu (zorunlu)')).toHaveValue('Taslak not');
  });

  it('adds and removes rows and keeps the last row', async () => {
    api.listOutcomeSets.mockResolvedValue([]);
    renderHistory();

    expect(await screen.findByText('Bu dersin öğrenme çıktısı sürümü yok.')).toBeInTheDocument();
    await openEditor();

    const onlyDelete = screen.getByRole('button', { name: 'Çıktı 1 sil' });
    expect(onlyDelete).toBeDisabled();
    expect(onlyDelete).toHaveAttribute('title', 'Bir sürümde en az bir çıktı olmalı.');

    fireEvent.change(screen.getByLabelText('Çıktı 1 açıklaması'), { target: { value: 'Birinci' } });
    fireEvent.click(screen.getByRole('button', { name: /Çıktı ekle/ }));
    fireEvent.change(screen.getByLabelText('Çıktı 2 açıklaması'), { target: { value: 'İkinci' } });
    expect(screen.getByRole('button', { name: 'Çıktı 1 sil' })).toBeEnabled();

    fireEvent.click(screen.getByRole('button', { name: 'Çıktı 1 sil' }));

    expect(screen.queryByLabelText('Çıktı 2 açıklaması')).not.toBeInTheDocument();
    expect(screen.getByLabelText('Çıktı 1 açıklaması')).toHaveValue('İkinci');
    expect(screen.getByRole('button', { name: 'Çıktı 1 sil' })).toBeDisabled();
  });

  it('clears the error when the editor is cancelled', async () => {
    api.listOutcomeSets.mockResolvedValue(sets);
    api.createOutcomeSet.mockRejectedValue(conflictError());
    renderHistory();

    await openEditor();
    fireEvent.change(screen.getByLabelText('Sürüm notu (zorunlu)'), { target: { value: 'Not' } });
    fireEvent.click(screen.getByRole('button', { name: 'Yeni sürümü kaydet' }));
    expect(await screen.findByRole('alert')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Vazgeç' }));
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();

    await openEditor();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('closes the draft when the course changes', async () => {
    api.listOutcomeSets.mockResolvedValue(sets);
    const queryClient = newClient();
    const { rerender } = render(ui(queryClient, 7));

    await openEditor();
    fireEvent.change(screen.getByLabelText('Sürüm notu (zorunlu)'), { target: { value: 'Not' } });

    rerender(ui(queryClient, 8));

    await waitFor(() => expect(api.listOutcomeSets).toHaveBeenCalledWith(8));
    expect(screen.queryByLabelText('Sürüm notu (zorunlu)')).not.toBeInTheDocument();
    expect(screen.queryByLabelText('Çıktı 1 kodu')).not.toBeInTheDocument();
  });
});
