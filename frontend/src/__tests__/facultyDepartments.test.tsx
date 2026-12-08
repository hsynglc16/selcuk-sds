// src/__tests__/facultyDepartments.test.tsx
import React from 'react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import type { DepartmentDto } from '../types';

const departmentsApi = vi.hoisted(() => ({
  list: vi.fn(),
  create: vi.fn(),
  update: vi.fn(),
}));

vi.mock('../api/client', () => ({
  departmentsApi,
  roleAssignmentsApi: { list: vi.fn() },
  termsApi: { list: vi.fn() },
  usersApi: { list: vi.fn() },
  // Mirrors the real helper: ProblemDetails `errors` are flattened and joined.
  extractErrorMessage: (err: unknown, fallback = 'hata') => {
    const errors = (err as { response?: { data?: { errors?: Record<string, string[]> } } })?.response?.data?.errors;
    const messages = errors ? Object.values(errors).flat() : [];
    return messages.length > 0 ? messages.join(' ') : fallback;
  },
}));

// The departments section does not use auth or the layout; keep the page module isolated.
vi.mock('../context/AuthContext', () => ({
  useAuth: () => ({ user: null, refreshProfile: vi.fn() }),
}));
vi.mock('../components/AppLayout', () => ({
  AppLayout: ({ children }: { children: React.ReactNode }) => <div>{children}</div>,
}));

import { DepartmentsSection } from '../pages/FacultyPanelPage';

const dept = (over: Partial<DepartmentDto> = {}): DepartmentDto => ({
  id: 1,
  code: 'BM',
  name: 'Bilgisayar Mühendisliği',
  isActive: true,
  headFullName: null,
  bolognaProgramId: null,
  bolognaSyncedAt: null,
  ...over,
});

const renderSection = (departments: DepartmentDto[]) => {
  departmentsApi.list.mockResolvedValue(departments);
  departmentsApi.update.mockResolvedValue(departments[0]);
  departmentsApi.create.mockResolvedValue(departments[0]);
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={queryClient}>
      <DepartmentsSection />
    </QueryClientProvider>
  );
};

afterEach(() => vi.clearAllMocks());

describe('DepartmentsSection — Bologna program id', () => {
  it('shows Tanımlı / Tanımsız in the table', async () => {
    renderSection([
      dept({ id: 1, code: 'BM', bolognaProgramId: 'teknoloji-bm-lisans' }),
      dept({ id: 2, code: 'EE', name: 'Elektrik', bolognaProgramId: null }),
    ]);

    expect(await screen.findByText('Tanımlı')).toBeInTheDocument();
    expect(screen.getByText('Tanımsız')).toBeInTheDocument();
  });

  it('pre-fills the id when editing and sends null when cleared', async () => {
    renderSection([dept({ bolognaProgramId: 'teknoloji-bm-lisans' })]);

    fireEvent.click(await screen.findByRole('button', { name: /Düzenle/ }));
    const input = screen.getByLabelText('Bologna program kimliği') as HTMLInputElement;
    expect(input.value).toBe('teknoloji-bm-lisans');

    fireEvent.change(input, { target: { value: '' } });
    fireEvent.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => expect(departmentsApi.update).toHaveBeenCalledTimes(1));
    expect(departmentsApi.update).toHaveBeenCalledWith(1, {
      code: 'BM',
      name: 'Bilgisayar Mühendisliği',
      isActive: true,
      bolognaProgramId: null,
    });
  });

  it('lower-cases the id as typed and sends it', async () => {
    renderSection([dept()]);

    fireEvent.click(await screen.findByRole('button', { name: /Düzenle/ }));
    const input = screen.getByLabelText('Bologna program kimliği') as HTMLInputElement;
    expect(input.value).toBe('');

    fireEvent.change(input, { target: { value: 'Teknoloji-BM_Lisans' } });
    expect(input.value).toBe('teknoloji-bm_lisans');
    fireEvent.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => expect(departmentsApi.update).toHaveBeenCalledTimes(1));
    expect(departmentsApi.update.mock.calls[0][1]).toMatchObject({ bolognaProgramId: 'teknoloji-bm_lisans' });
  });

  it('does not trim while typing; the pattern blocks ids with spaces', async () => {
    renderSection([dept()]);

    fireEvent.click(await screen.findByRole('button', { name: /Düzenle/ }));
    const input = screen.getByLabelText('Bologna program kimliği') as HTMLInputElement;
    fireEvent.change(input, { target: { value: 'teknoloji-bm ' } });
    expect(input.value).toBe('teknoloji-bm ');
    expect(input.validity.patternMismatch).toBe(true);

    fireEvent.click(screen.getByRole('button', { name: 'Kaydet' }));
    await new Promise((r) => setTimeout(r, 50));
    expect(departmentsApi.update).not.toHaveBeenCalled();
  });

  it('trims surrounding spaces on blur so pasted ids can be saved', async () => {
    renderSection([dept()]);

    fireEvent.click(await screen.findByRole('button', { name: /Düzenle/ }));
    const input = screen.getByLabelText('Bologna program kimliği') as HTMLInputElement;
    fireEvent.change(input, { target: { value: '  teknoloji-bm ' } });
    fireEvent.blur(input);
    expect(input.value).toBe('teknoloji-bm');

    fireEvent.click(screen.getByRole('button', { name: 'Kaydet' }));
    await waitFor(() => expect(departmentsApi.update).toHaveBeenCalledTimes(1));
    expect(departmentsApi.update.mock.calls[0][1]).toMatchObject({ bolognaProgramId: 'teknoloji-bm' });
  });

  it('shows the backend validation message under the field', async () => {
    renderSection([dept()]);
    departmentsApi.update.mockRejectedValue({
      response: { status: 400, data: { errors: { BolognaProgramId: ['Geçersiz program kimliği.'] } } },
    });

    fireEvent.click(await screen.findByRole('button', { name: /Düzenle/ }));
    fireEvent.change(screen.getByLabelText('Bologna program kimliği'), { target: { value: 'abc' } });
    fireEvent.click(screen.getByRole('button', { name: 'Kaydet' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('Geçersiz program kimliği.');
    // Field errors are shown once, under the field, not again in the top alert.
    expect(screen.getAllByText('Geçersiz program kimliği.')).toHaveLength(1);
    expect(screen.getByLabelText('Bologna program kimliği')).toHaveAttribute('aria-invalid', 'true');
  });

  it('keeps non-field errors in the top alert', async () => {
    renderSection([dept()]);
    departmentsApi.update.mockRejectedValue({
      response: { status: 400, data: { errors: { Code: ['Kod zaten kullanılıyor.'] } } },
    });

    fireEvent.click(await screen.findByRole('button', { name: /Düzenle/ }));
    fireEvent.click(screen.getByRole('button', { name: 'Kaydet' }));

    expect(await screen.findByText('Kod zaten kullanılıyor.')).toBeInTheDocument();
    expect(screen.getByLabelText('Bologna program kimliği')).not.toHaveAttribute('aria-invalid');
  });

  it('create sends null when the id is left blank', async () => {
    renderSection([dept()]);

    fireEvent.click(await screen.findByRole('button', { name: /Yeni Bölüm/ }));
    fireEvent.change(screen.getByLabelText('Bölüm Kodu'), { target: { value: 'ee' } });
    fireEvent.change(screen.getByLabelText('Bölüm Adı'), { target: { value: 'Elektrik' } });
    fireEvent.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => expect(departmentsApi.create).toHaveBeenCalledTimes(1));
    expect(departmentsApi.create).toHaveBeenCalledWith({
      code: 'EE',
      name: 'Elektrik',
      isActive: true,
      bolognaProgramId: null,
    });
    expect(departmentsApi.update).not.toHaveBeenCalled();
  });
});
