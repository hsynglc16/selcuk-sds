// src/__tests__/departmentHeads.test.tsx
import React from 'react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import type { DepartmentHeadRowDto } from '../api/systemAdmin';

const api = vi.hoisted(() => ({ departmentHeads: vi.fn(), createDepartmentHead: vi.fn() }));

vi.mock('../api/systemAdmin', async (importOriginal) => {
  const real = await importOriginal<typeof import('../api/systemAdmin')>();
  return { ...real, systemAdminApi: { ...real.systemAdminApi, ...api } };
});
vi.mock('../api/client', () => ({
  extractErrorMessage: (err: unknown, fallback = 'hata') =>
    (err as { response?: { data?: { message?: string } } })?.response?.data?.message ?? fallback,
}));
vi.mock('../api/ai', () => ({ aiApi: {} }));
vi.mock('../components/AppLayout', () => ({
  AppLayout: ({ children }: { children: React.ReactNode }) => <div>{children}</div>,
}));
vi.mock('../context/AuthContext', () => ({ useAuth: () => ({ user: { id: 1 } }) }));

import { DepartmentHeadsCard } from '../pages/SystemAdminPage';

const row = (over: Partial<DepartmentHeadRowDto>): DepartmentHeadRowDto => ({
  departmentId: 1,
  departmentName: 'Bilgisayar Mühendisliği',
  bolognaProgramId: 'p-bm',
  source: 'NotOnBologna',
  ...over,
});

const renderCard = (onCreated = vi.fn()) =>
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <DepartmentHeadsCard onCreated={onCreated} onClose={() => undefined} />
    </QueryClientProvider>
  );

afterEach(() => vi.clearAllMocks());

describe('Sistem Admini: Bologna’dan bölüm başkanları', () => {
  it('prefills from Bologna, asks for manual entry otherwise and shows existing heads', async () => {
    api.departmentHeads.mockResolvedValue([
      row({ departmentId: 1, departmentName: 'Yazılım', source: 'Bologna', fullName: 'Ayşe Çelik', title: 'Prof. Dr.', email: 'ayse@selcuk.edu.tr' }),
      row({ departmentId: 2, departmentName: 'Makine', source: 'NotOnBologna' }),
      row({ departmentId: 3, departmentName: 'Metalurji', source: 'HasHead', currentHeadName: 'Ali Veli', currentHeadEmail: 'ali@selcuk.edu.tr' }),
    ]);
    renderCard();

    expect(await screen.findByLabelText('Yazılım ad soyad')).toHaveValue('Ayşe Çelik');
    expect(screen.getByLabelText('Yazılım unvan')).toHaveValue('Prof. Dr.');
    expect(screen.getByText('Bologna’dan alındı')).toBeInTheDocument();
    expect(screen.getByLabelText('Makine ad soyad')).toHaveValue('');
    expect(screen.getByText('Bologna’da bilgi yok, elle girin')).toBeInTheDocument();
    expect(screen.getByText(/Ali Veli/)).toBeInTheDocument();
    expect(screen.queryByLabelText('Metalurji ad soyad')).not.toBeInTheDocument();
  });

  it('opens the account with the entered details and reports the temporary password', async () => {
    api.departmentHeads.mockResolvedValue([row({ departmentId: 7, departmentName: 'Makine' })]);
    api.createDepartmentHead.mockResolvedValue({ user: { email: 'mehmet@selcuk.edu.tr' }, temporaryPassword: 'Gecici-123' });
    const onCreated = vi.fn();
    renderCard(onCreated);

    fireEvent.change(await screen.findByLabelText('Makine ad soyad'), { target: { value: 'Mehmet Kaya' } });
    fireEvent.change(screen.getByLabelText('Makine e-posta'), { target: { value: 'mehmet@selcuk.edu.tr' } });
    fireEvent.change(screen.getByLabelText('Makine personel no'), { target: { value: '40001' } });
    fireEvent.click(screen.getByRole('button', { name: 'Hesap Aç' }));

    await waitFor(() => expect(onCreated).toHaveBeenCalledWith('mehmet@selcuk.edu.tr', 'Gecici-123'));
    expect(api.createDepartmentHead).toHaveBeenCalledWith({
      departmentId: 7, title: undefined, fullName: 'Mehmet Kaya', email: 'mehmet@selcuk.edu.tr', personnelId: '40001',
    });
  });

  it('explains what to do when the system has no departments', async () => {
    api.departmentHeads.mockResolvedValue([]);
    renderCard();

    expect(await screen.findByRole('status')).toHaveTextContent('Sistemde bölüm yok');
  });

  it('shows the server error on the row', async () => {
    api.departmentHeads.mockResolvedValue([row({ departmentId: 7, departmentName: 'Makine' })]);
    api.createDepartmentHead.mockRejectedValue({ response: { data: { message: 'Bu bölümün zaten aktif bir başkanı var.' } } });
    renderCard();

    fireEvent.change(await screen.findByLabelText('Makine ad soyad'), { target: { value: 'Mehmet Kaya' } });
    fireEvent.change(screen.getByLabelText('Makine e-posta'), { target: { value: 'mehmet@selcuk.edu.tr' } });
    fireEvent.change(screen.getByLabelText('Makine personel no'), { target: { value: '40001' } });
    fireEvent.click(screen.getByRole('button', { name: 'Hesap Aç' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('Bu bölümün zaten aktif bir başkanı var.');
  });
});
