// src/__tests__/bolognaTermSetup.test.tsx
import React from 'react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import type { TermDto, TermSetupCourseDto, TermSetupResultDto } from '../types';

const api = vi.hoisted(() => ({
  preview: vi.fn(),
  setup: vi.fn(),
  terms: vi.fn(),
  departments: vi.fn(),
}));

vi.mock('../api/client', () => ({
  bolognaTermSetupApi: { preview: api.preview, setup: api.setup },
  termsApi: { list: api.terms },
  departmentsApi: { list: api.departments },
  extractErrorMessage: (_err: unknown, fallback = 'hata') => fallback,
}));

vi.mock('../context/AuthContext', () => ({
  useAuth: () => ({
    profile: { headOfDepartments: [{ id: 3, code: 'BM', name: 'Bilgisayar Mühendisliği' }] },
    isFacultyManagement: false,
    user: null,
  }),
}));

vi.mock('../components/AppLayout', () => ({
  AppLayout: ({ children }: { children: React.ReactNode }) => <div>{children}</div>,
}));

import { BolognaTermSetupPage } from '../pages/BolognaTermSetupPage';
import { groupTermSetupCourses, runInChunks } from '../lib/termSetup';

const term: TermDto = {
  id: 7,
  academicYear: '2026-2027',
  season: 'Fall',
  status: 'Active',
  startDate: '2026-09-01',
  endDate: '2027-06-30',
  label: '2026-2027 Güz',
};

const course = (id: string, semester: number | null, over: Partial<TermSetupCourseDto> = {}): TermSetupCourseDto => ({
  bolognaCourseId: id,
  code: `C${id}`,
  name: `Ders ${id}`,
  semester,
  classYear: semester ? Math.ceil(semester / 2) : null,
  ects: 5,
  courseType: semester ? 'Compulsory' : 'Elective',
  coordinatorRawName: 'DR. ÖĞRETİM ÜYESİ SEMA SERVİ',
  instructorName: 'Sema Servi',
  matchedUserId: null,
  matchedUserFullName: null,
  existsInCatalog: false,
  alreadyOffered: false,
  ...over,
});

// 11 in yarıyıl 1, 11 in yarıyıl 3 (one already open), 1 without semester → 22 selectable.
const courses: TermSetupCourseDto[] = [
  ...Array.from({ length: 11 }, (_, i) => course(`1${i}`, 1)),
  ...Array.from({ length: 10 }, (_, i) => course(`3${i}`, 3, { matchedUserId: 9, matchedUserFullName: 'Esma Eryılmaz Doğan' })),
  course('40', 3, { alreadyOffered: true, existsInCatalog: true }),
  course('99', null),
];

function renderPage() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={['/department/bologna-term-setup?departmentId=3']}>
        <BolognaTermSetupPage />
      </MemoryRouter>
    </QueryClientProvider>
  );
}

afterEach(() => vi.clearAllMocks());

describe('Dönemi Bologna’dan başlat', () => {
  it('groups by sınıf/yarıyıl, checks everything open-able, counts and saves in chunks of 10', async () => {
    api.terms.mockResolvedValue([term]);
    api.departments.mockResolvedValue([]);
    api.preview.mockResolvedValue({ term: { ...term }, courses });
    api.setup.mockImplementation(
      async (_dept: number, _term: number, ids: string[]): Promise<TermSetupResultDto> => ({
        results: ids.map((id) => ({
          bolognaCourseId: id,
          code: `C${id}`,
          status: 'Created',
          offeringId: Number(id),
          responsibleFullName: id.startsWith('1') || id === '99' ? 'Sema Servi' : 'Esma Eryılmaz Doğan',
          userCreated: id === '10',
        })),
      })
    );

    renderPage();
    const fetchButton = await screen.findByRole('button', { name: 'Listeyi getir' });
    await waitFor(() => expect(fetchButton).not.toBeDisabled());
    fireEvent.click(fetchButton);

    expect(await screen.findByText('1. Sınıf – 1. Yarıyıl')).toBeInTheDocument();
    expect(screen.getByText('2. Sınıf – 3. Yarıyıl')).toBeInTheDocument();
    expect(screen.getByText('Seçmeli havuz')).toBeInTheDocument();
    expect(api.preview).toHaveBeenCalledWith(3, 7);

    // All selectable rows are checked; the already-open one is unchecked and disabled.
    expect(screen.getByTestId('selected-count')).toHaveTextContent('22 ders seçili');
    const open = screen.getByRole('checkbox', { name: 'C40 Ders 40' });
    expect(open).not.toBeChecked();
    expect(open).toBeDisabled();
    expect(screen.getByRole('checkbox', { name: 'C10 Ders 10' })).toBeChecked();
    expect(screen.getAllByText('Yeni hesap: Sema Servi').length).toBeGreaterThan(0);
    expect(screen.getAllByText('Zaten açık').length).toBe(1);

    fireEvent.click(screen.getByRole('checkbox', { name: 'C11 Ders 11' }));
    expect(screen.getByTestId('selected-count')).toHaveTextContent('21 ders seçili');

    // Group toggle: "Tümünü kaldır" then "Tümünü seç" on yarıyıl 1.
    const group1 = screen.getByRole('region', { name: '1. Sınıf – 1. Yarıyıl' });
    fireEvent.click(within(group1).getByRole('button', { name: 'Tümünü seç' }));
    expect(screen.getByTestId('selected-count')).toHaveTextContent('22 ders seçili');
    fireEvent.click(within(group1).getByRole('button', { name: 'Tümünü kaldır' }));
    expect(screen.getByTestId('selected-count')).toHaveTextContent('11 ders seçili');
    fireEvent.click(within(group1).getByRole('button', { name: 'Tümünü seç' }));
    fireEvent.click(screen.getByRole('checkbox', { name: 'C11 Ders 11' }));
    expect(screen.getByTestId('selected-count')).toHaveTextContent('21 ders seçili');

    fireEvent.click(screen.getByRole('button', { name: 'Kaydet ve dönemi başlat' }));

    await screen.findByText('Oluşturulan kullanıcı hesapları (1):');
    expect(api.setup).toHaveBeenCalledTimes(3);
    const sent = api.setup.mock.calls.map((c) => c[2] as string[]);
    expect(sent.map((ids) => ids.length)).toEqual([10, 10, 1]);
    expect(sent.flat()).not.toContain('11');
    expect(sent.flat()).not.toContain('40');
    expect(api.setup.mock.calls.every((c) => c[0] === 3 && c[1] === 7)).toBe(true);
    expect(screen.getByText('Geçici şifre için Kullanıcılar → Şifre sıfırla.')).toBeInTheDocument();
    expect(screen.getByText(/21 ders açıldı/)).toBeInTheDocument();
  });

  it('offers a retry for failed courses only', async () => {
    api.terms.mockResolvedValue([term]);
    api.departments.mockResolvedValue([]);
    api.preview.mockResolvedValue({ term, courses: [course('10', 1), course('12', 1)] });
    api.setup
      .mockResolvedValueOnce({
        results: [
          { bolognaCourseId: '10', code: 'C10', status: 'Created', userCreated: false, responsibleFullName: 'Sema Servi' },
          { bolognaCourseId: '12', code: 'C12', status: 'Failed', userCreated: false, error: 'Ders ayrıntısı alınamadı' },
        ],
      })
      .mockResolvedValueOnce({
        results: [{ bolognaCourseId: '12', code: 'C12', status: 'Created', userCreated: false, responsibleFullName: 'Sema Servi' }],
      });

    renderPage();
    const fetchButton = await screen.findByRole('button', { name: 'Listeyi getir' });
    await waitFor(() => expect(fetchButton).not.toBeDisabled());
    fireEvent.click(fetchButton);
    fireEvent.click(await screen.findByRole('button', { name: 'Kaydet ve dönemi başlat' }));

    fireEvent.click(await screen.findByRole('button', { name: 'Başarısızları tekrar dene' }));
    await waitFor(() => expect(api.setup).toHaveBeenCalledTimes(2));
    expect(api.setup.mock.calls[1][2]).toEqual(['12']);
    await waitFor(() => expect(screen.queryByRole('button', { name: 'Başarısızları tekrar dene' })).not.toBeInTheDocument());
    expect(screen.getByText(/2 ders açıldı/)).toBeInTheDocument();
  });
});

describe('termSetup helpers', () => {
  it('orders groups by yarıyıl and puts the elective pool last', () => {
    const groups = groupTermSetupCourses([course('a', null), course('b', 3), course('c', 1)]);
    expect(groups.map((g) => g.label)).toEqual(['1. Sınıf – 1. Yarıyıl', '2. Sınıf – 3. Yarıyıl', 'Seçmeli havuz']);
  });

  it('keeps going after a failed chunk and reports progress', async () => {
    const progress: number[] = [];
    const { results, failedChunks } = await runInChunks(
      ['1', '2', '3', '4', '5'],
      2,
      async (chunk) => {
        if (chunk.includes('3')) throw new Error('down');
        return chunk;
      },
      (done) => progress.push(done)
    );
    expect(results).toEqual(['1', '2', '5']);
    expect(failedChunks).toEqual([{ ids: ['3', '4'], error: expect.any(Error) }]);
    expect(progress).toEqual([2, 4, 5]);
  });
});
