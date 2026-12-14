// src/__tests__/departmentHeads.test.tsx
import React from 'react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import type { DeanRowDto, DepartmentHeadRowDto, DepartmentHeadsDto } from '../api/systemAdmin';

const api = vi.hoisted(() => ({ departmentHeads: vi.fn(), createDepartmentHead: vi.fn(), createAccount: vi.fn() }));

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
  source: 'NotInDirectory',
  ...over,
});
const dean = (over: Partial<DeanRowDto> = {}): DeanRowDto => ({ source: 'HasHead', currentName: 'Deniz Dekan', currentEmail: 'dd@selcuk.edu.tr', ...over });
const list = (departments: DepartmentHeadRowDto[], d: DeanRowDto = dean()): DepartmentHeadsDto => ({ dean: d, departments });

const renderCard = (onCreated = vi.fn()) =>
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <DepartmentHeadsCard onCreated={onCreated} onClose={() => undefined} />
    </QueryClientProvider>
  );

const fillAndSubmit = async (label: string, name: string, email: string, personnelId: string) => {
  fireEvent.change(await screen.findByLabelText(`${label} ad soyad`), { target: { value: name } });
  fireEvent.change(screen.getByLabelText(`${label} e-posta`), { target: { value: email } });
  fireEvent.change(screen.getByLabelText(`${label} personel no`), { target: { value: personnelId } });
};

afterEach(() => vi.clearAllMocks());

describe('Sistem Admini: dekan ve bölüm başkanları', () => {
  it('prefills from the staff directory, asks for manual entry otherwise and shows existing accounts', async () => {
    api.departmentHeads.mockResolvedValue(list([
      row({ departmentId: 1, departmentName: 'Yazılım', source: 'Directory', fullName: 'Ayşe Çelik', title: 'Prof. Dr.', email: 'ayse@selcuk.edu.tr' }),
      row({ departmentId: 2, departmentName: 'Makine', source: 'NotInDirectory' }),
      row({ departmentId: 3, departmentName: 'Metalurji', source: 'HasHead', currentHeadName: 'Ali Veli', currentHeadEmail: 'ali@selcuk.edu.tr' }),
    ]));
    renderCard();

    expect(await screen.findByLabelText('Yazılım ad soyad')).toHaveValue('Ayşe Çelik');
    expect(screen.getByLabelText('Yazılım unvan')).toHaveValue('Prof. Dr.');
    expect(screen.getByText('Personel rehberinden alındı')).toBeInTheDocument();
    expect(screen.getByLabelText('Makine ad soyad')).toHaveValue('');
    expect(screen.getByText('Rehberde bulunamadı, elle girin')).toBeInTheDocument();
    expect(screen.getByText(/Ali Veli/)).toBeInTheDocument();
    expect(screen.queryByLabelText('Metalurji ad soyad')).not.toBeInTheDocument();
    expect(screen.getByText(/Deniz Dekan/)).toBeInTheDocument();
  });

  it('opens the dean account from the directory details as Dekanlık', async () => {
    api.departmentHeads.mockResolvedValue(list([], dean({ source: 'Directory', currentName: null, fullName: 'Deniz Dekan', title: 'Prof. Dr.', email: 'dd@selcuk.edu.tr' })));
    api.createAccount.mockResolvedValue({ user: { email: 'dd@selcuk.edu.tr' }, temporaryPassword: 'Gecici-1' });
    const onCreated = vi.fn();
    renderCard(onCreated);

    expect(await screen.findByLabelText('Teknoloji Fakültesi Dekanı ad soyad')).toHaveValue('Deniz Dekan');
    fireEvent.change(screen.getByLabelText('Teknoloji Fakültesi Dekanı personel no'), { target: { value: '50001' } });
    fireEvent.click(screen.getByRole('button', { name: 'Hesap Aç' }));

    await waitFor(() => expect(onCreated).toHaveBeenCalledWith('dd@selcuk.edu.tr', 'Gecici-1'));
    expect(api.createAccount).toHaveBeenCalledWith({
      title: 'Prof. Dr.', fullName: 'Deniz Dekan', email: 'dd@selcuk.edu.tr', personnelId: '50001', role: 'FacultyManagement',
    });
  });

  it('opens a department head account with the entered details', async () => {
    api.departmentHeads.mockResolvedValue(list([row({ departmentId: 7, departmentName: 'Makine' })]));
    api.createDepartmentHead.mockResolvedValue({ user: { email: 'mehmet@selcuk.edu.tr' }, temporaryPassword: 'Gecici-123' });
    const onCreated = vi.fn();
    renderCard(onCreated);

    await fillAndSubmit('Makine', 'Mehmet Kaya', 'mehmet@selcuk.edu.tr', '40001');
    fireEvent.click(screen.getByRole('button', { name: 'Hesap Aç' }));

    await waitFor(() => expect(onCreated).toHaveBeenCalledWith('mehmet@selcuk.edu.tr', 'Gecici-123'));
    expect(api.createDepartmentHead).toHaveBeenCalledWith({
      departmentId: 7, title: undefined, fullName: 'Mehmet Kaya', email: 'mehmet@selcuk.edu.tr', personnelId: '40001',
    });
  });

  it('lists a directory head whose department is not in the system but does not open the account', async () => {
    api.departmentHeads.mockResolvedValue(list([
      row({ departmentId: null, departmentName: 'Robotik', source: 'Directory', fullName: 'Robot Başkan', email: 'rb@selcuk.edu.tr' }),
    ]));
    renderCard();

    expect(await screen.findByLabelText('Robotik ad soyad')).toHaveValue('Robot Başkan');
    expect(screen.getByRole('button', { name: 'Hesap Aç' })).toBeDisabled();
    expect(screen.getByText(/Bölüm sistemde yok/)).toBeInTheDocument();
  });

  it('explains what to do when there are no departments', async () => {
    api.departmentHeads.mockResolvedValue(list([]));
    renderCard();

    expect(await screen.findByRole('status')).toHaveTextContent('Sistemde bölüm yok');
  });

  it('shows the server error on the row', async () => {
    api.departmentHeads.mockResolvedValue(list([row({ departmentId: 7, departmentName: 'Makine' })]));
    api.createDepartmentHead.mockRejectedValue({ response: { data: { message: 'Bu bölümün zaten aktif bir başkanı var.' } } });
    renderCard();

    await fillAndSubmit('Makine', 'Mehmet Kaya', 'mehmet@selcuk.edu.tr', '40001');
    fireEvent.click(screen.getByRole('button', { name: 'Hesap Aç' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('Bu bölümün zaten aktif bir başkanı var.');
  });
});
