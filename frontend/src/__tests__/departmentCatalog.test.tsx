// src/__tests__/departmentCatalog.test.tsx
import React from 'react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter, Route, Routes, useParams } from 'react-router-dom';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import type { BolognaImportSummaryDto, CatalogCourseDto, DepartmentDto } from '../types';

const api = vi.hoisted(() => ({
  catalogList: vi.fn(),
  departmentsList: vi.fn(),
  current: vi.fn(),
  start: vi.fn(),
  getErrorCode: vi.fn(),
  getConflictBatchId: vi.fn(),
}));

vi.mock('../api/client', () => ({
  catalogCoursesApi: { list: api.catalogList },
  departmentsApi: { list: api.departmentsList },
  bolognaImportsApi: { current: api.current, start: api.start },
  offeringsApi: {},
  passwordResetsApi: {},
  termsApi: {},
  usersApi: {},
  extractErrorMessage: (_err: unknown, fallback = 'hata') => fallback,
  getErrorCode: api.getErrorCode,
  getConflictBatchId: api.getConflictBatchId,
}));

vi.mock('../context/AuthContext', () => ({
  useAuth: () => ({ profile: null, isFacultyManagement: false, user: null }),
}));

vi.mock('../components/AppLayout', () => ({
  AppLayout: ({ children }: { children: React.ReactNode }) => <div>{children}</div>,
}));

vi.mock('../components/bologna/OutcomeSetHistory', () => ({
  OutcomeSetHistory: ({ courseId, canEdit }: { courseId: number; canEdit: boolean }) => (
    <div>{`history ${courseId} canEdit=${canEdit}`}</div>
  ),
}));

import { CatalogSection } from '../pages/DepartmentPanelPage';

const dept = (over: Partial<DepartmentDto> = {}): DepartmentDto => ({
  id: 3,
  code: 'BM',
  name: 'Bilgisayar Mühendisliği',
  isActive: true,
  bolognaProgramId: '123',
  ...over,
});

const course = (over: Partial<CatalogCourseDto> = {}): CatalogCourseDto => ({
  id: 1,
  departmentId: 3,
  departmentName: 'Bilgisayar Mühendisliği',
  courseCode: 'BIL301',
  courseName: 'Veri Yapıları',
  semester: 3,
  credit: 3,
  ects: 5,
  offeringCount: 0,
  courseType: 'Compulsory',
  isActiveInCatalog: true,
  latestOutcomeVersionNo: 2,
  latestOutcomeSource: 'Bologna',
  ...over,
});

const summary: BolognaImportSummaryDto = {
  id: 9,
  departmentId: 3,
  status: 'Ready',
  startedAt: '2026-12-08T10:00:00Z',
  startedByFullName: 'Test Kullanıcı',
  totalItems: 4,
  pendingDetails: 0,
  failedDetails: 0,
};

const ImportPageStub: React.FC = () => <div>{`import page ${useParams().batchId}`}</div>;

function renderSection(departmentId: number | 'ALL' = 3) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
  return render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={['/department']}>
        <Routes>
          <Route
            path="/department"
            element={
              <CatalogSection
                departments={[{ id: 3, code: 'BM', name: 'Bilgisayar Mühendisliği' }]}
                departmentId={departmentId}
              />
            }
          />
          <Route path="/department/bologna-imports/:batchId" element={<ImportPageStub />} />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>
  );
}

const startButton = () => screen.getByRole('button', { name: /Bologna'dan güncelle/ });

/** Ready state: program id set, no open import. */
function arrangeReady() {
  api.departmentsList.mockResolvedValue([dept()]);
  api.catalogList.mockResolvedValue([]);
  api.current.mockResolvedValue(null);
}

afterEach(() => vi.clearAllMocks());

describe('CatalogSection', () => {
  it('warns and disables the import when the department has no Bologna program id', async () => {
    api.departmentsList.mockResolvedValue([dept({ bolognaProgramId: null })]);
    api.catalogList.mockResolvedValue([]);
    api.current.mockResolvedValue(null);

    renderSection();

    expect(await screen.findByText(/Bologna program kimliği tanımlı değil/)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /Bologna'dan güncelle/ })).toBeDisabled();
  });

  it('shows the open import banner and disables a new import', async () => {
    api.departmentsList.mockResolvedValue([dept()]);
    api.catalogList.mockResolvedValue([]);
    api.current.mockResolvedValue(summary);

    renderSection();

    expect(await screen.findByText(/Devam eden aktarım var/)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Aktarımı aç' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /Bologna'dan güncelle/ })).toBeDisabled();
  });

  it('shows the outcome version and marks courses missing from the catalog', async () => {
    api.departmentsList.mockResolvedValue([dept()]);
    api.catalogList.mockResolvedValue([
      course(),
      course({ id: 2, courseCode: 'BIL999', isActiveInCatalog: false, latestOutcomeVersionNo: null }),
    ]);
    api.current.mockResolvedValue(null);

    renderSection();

    expect(await screen.findByText('v2 · Bologna')).toBeInTheDocument();
    expect(screen.getAllByText('Katalogda yok')).toHaveLength(1);
    expect(screen.getByRole('button', { name: 'BIL301 ayrıntıları' })).toHaveAttribute('aria-expanded', 'false');
    await waitFor(() => expect(screen.getByRole('button', { name: /Bologna'dan güncelle/ })).toBeEnabled());
  });

  it('starts an import and opens its page', async () => {
    arrangeReady();
    api.start.mockResolvedValue({ ...summary, id: 42, status: 'Fetching' });

    renderSection();
    await waitFor(() => expect(startButton()).toBeEnabled());
    fireEvent.click(startButton());

    expect(await screen.findByText('import page 42')).toBeInTheDocument();
    expect(api.start).toHaveBeenCalledWith(3);
  });

  it('opens the existing batch on 409 IMPORT_IN_PROGRESS', async () => {
    arrangeReady();
    api.start.mockRejectedValue(new Error('conflict'));
    api.getErrorCode.mockReturnValue('IMPORT_IN_PROGRESS');
    api.getConflictBatchId.mockReturnValue(17);

    renderSection();
    await waitFor(() => expect(startButton()).toBeEnabled());
    fireEvent.click(startButton());

    expect(await screen.findByText('import page 17')).toBeInTheDocument();
  });

  it('shows the error message when Bologna is unavailable or the program is missing', async () => {
    arrangeReady();
    api.start.mockRejectedValue(new Error('bad gateway'));
    api.getErrorCode.mockReturnValue('BOLOGNA_UNAVAILABLE');
    api.getConflictBatchId.mockReturnValue(undefined);

    renderSection();
    await waitFor(() => expect(startButton()).toBeEnabled());
    fireEvent.click(startButton());

    expect(await screen.findByText("Bologna'dan liste alınamadı.")).toBeInTheDocument();
    expect(screen.queryByText(/import page/)).not.toBeInTheDocument();
  });

  it('disables the import when all departments are selected', async () => {
    arrangeReady();
    api.catalogList.mockResolvedValue([course()]);

    renderSection('ALL');

    expect(await screen.findByText('BIL301')).toBeInTheDocument();
    expect(startButton()).toBeDisabled();
    expect(startButton()).toHaveAttribute('title', 'Önce bir bölüm seçin.');
    expect(api.current).not.toHaveBeenCalled();
  });

  it('expands a row into the outcome history with edit rights only for in-scope departments', async () => {
    arrangeReady();
    api.catalogList.mockResolvedValue([
      course(),
      course({ id: 2, courseCode: 'MAT101', departmentId: 8, departmentName: 'Matematik' }),
    ]);

    renderSection('ALL');

    const own = await screen.findByRole('button', { name: 'BIL301 ayrıntıları' });
    expect(own).toHaveAttribute('aria-controls', 'course-details-1');
    fireEvent.click(own);
    expect(own).toHaveAttribute('aria-expanded', 'true');
    expect(screen.getByText('history 1 canEdit=true')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'MAT101 ayrıntıları' }));
    expect(screen.getByText('history 2 canEdit=false')).toBeInTheDocument();
    expect(screen.queryByText(/history 1/)).not.toBeInTheDocument();
  });
});
