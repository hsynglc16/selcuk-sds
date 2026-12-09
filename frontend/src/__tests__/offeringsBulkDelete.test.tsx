import React from 'react';
import { describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import type { OfferingDto, TermDto } from '../types';

const api = vi.hoisted(() => ({
  offeringsList: vi.fn(),
  remove: vi.fn(),
}));

vi.mock('../api/client', () => ({
  catalogCoursesApi: { list: async () => [] },
  departmentsApi: { list: async () => [] },
  bolognaImportsApi: {},
  offeringsApi: { list: api.offeringsList, remove: api.remove },
  passwordResetsApi: {},
  termsApi: {
    list: async (): Promise<TermDto[]> => [
      { id: 2, academicYear: '2026-2027', season: 'Fall', status: 'Active', startDate: '2026-09-21', endDate: '2027-01-29', label: '2026-2027 Güz' },
    ],
  },
  usersApi: { directory: async () => [] },
  extractErrorMessage: (_err: unknown, fallback = 'hata') => fallback,
  getErrorCode: vi.fn(),
  getConflictBatchId: vi.fn(),
}));

vi.mock('../context/AuthContext', () => ({
  useAuth: () => ({ profile: null, isFacultyManagement: false, user: null }),
}));

vi.mock('../components/AppLayout', () => ({
  AppLayout: ({ children }: { children: React.ReactNode }) => <div>{children}</div>,
}));

import { OfferingsSection } from '../pages/DepartmentPanelPage';

const offering = (id: number, code: string, examCount = 0): OfferingDto => ({
  id,
  courseId: id,
  courseCode: code,
  courseName: `Ders ${code}`,
  departmentId: 3,
  departmentName: 'Bilgisayar Mühendisliği',
  termId: 2,
  academicYear: '2026-2027',
  season: 'Fall',
  termStatus: 'Active',
  staff: [],
  examCount,
});

const renderSection = () =>
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <MemoryRouter>
        <OfferingsSection departmentId={3} departments={[{ id: 3, code: 'BM', name: 'Bilgisayar Mühendisliği' }]} />
      </MemoryRouter>
    </QueryClientProvider>
  );

describe('Ders açılışları toplu silme', () => {
  it('selects only exam-free offerings and deletes each selected one after confirmation', async () => {
    api.offeringsList.mockResolvedValue([offering(1, 'A101'), offering(2, 'B202'), offering(3, 'C303', 2)]);
    api.remove.mockResolvedValue(undefined);
    renderSection();

    expect(await screen.findByText('A101')).toBeInTheDocument();
    expect(screen.getByRole('checkbox', { name: 'C303 dersini seç' })).toBeDisabled();
    expect(screen.getByRole('button', { name: /Seçilenleri Sil \(0\)/ })).toBeDisabled();

    fireEvent.click(screen.getByRole('checkbox', { name: 'Silinebilecek tüm dersleri seç' }));
    fireEvent.click(screen.getByRole('button', { name: /Seçilenleri Sil \(2\)/ }));

    const dialog = await screen.findByText(/2 ders açılışı/);
    expect(dialog).toBeInTheDocument();
    expect(api.remove).not.toHaveBeenCalled();

    fireEvent.click(screen.getByRole('button', { name: 'Evet, 2 dersi sil' }));

    await waitFor(() => expect(api.remove).toHaveBeenCalledTimes(2));
    expect(api.remove).toHaveBeenCalledWith(1);
    expect(api.remove).toHaveBeenCalledWith(2);
    expect(api.remove).not.toHaveBeenCalledWith(3);
    expect(await screen.findByText(/2 ders açılışı silindi/)).toBeInTheDocument();
  });

  it('reports the offerings the server refuses and keeps deleting the rest', async () => {
    api.offeringsList.mockResolvedValue([offering(1, 'A101'), offering(2, 'B202')]);
    api.remove.mockReset();
    api.remove.mockRejectedValueOnce(new Error('409')).mockResolvedValueOnce(undefined);
    renderSection();

    expect(await screen.findByText('B202')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('checkbox', { name: 'Silinebilecek tüm dersleri seç' }));
    fireEvent.click(screen.getByRole('button', { name: /Seçilenleri Sil \(2\)/ }));
    fireEvent.click(await screen.findByRole('button', { name: 'Evet, 2 dersi sil' }));

    await waitFor(() => expect(api.remove).toHaveBeenCalledTimes(2));
    expect(await screen.findByText(/1 ders açılışı silindi/)).toBeInTheDocument();
    expect(screen.getByText(/Silinemeyenler — A101: silinemedi/)).toBeInTheDocument();
  });
});
