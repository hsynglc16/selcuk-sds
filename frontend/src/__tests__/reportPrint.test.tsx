// src/__tests__/reportPrint.test.tsx
import React from 'react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import type { ExamAnalysisResponse, OfferingDto, StaffMemberDto, StudentExamDetailDto, StudentQuestionAnswerDto } from '../types';

const examsApi = vi.hoisted(() => ({ getAnalysis: vi.fn() }));
const offeringsApi = vi.hoisted(() => ({ get: vi.fn() }));
const reportsApi = vi.hoisted(() => ({ get: vi.fn(), download: vi.fn() }));

vi.mock('../api/client', () => ({
  examsApi,
  offeringsApi,
  extractErrorMessage: (_err: unknown, fallback = 'hata') => fallback,
}));
vi.mock('../api/reports', () => ({ reportsApi }));
vi.mock('../components/AppLayout', () => ({
  AppLayout: ({ children }: { children: React.ReactNode }) => <div>{children}</div>,
}));
vi.mock('../components/ReportWorkflowPanel', () => ({ ReportWorkflowPanel: () => null }));

import { buildOpticalRows, hasOpticalForm } from '../lib/opticalSheet';
import { signersFromStaff, signerName } from '../lib/reportSigners';
import { OpticalAnswerSheet } from '../components/report/OpticalAnswerSheet';
import { SignatureBlock } from '../components/report/SignatureBlock';
import { StudentReportPage } from '../pages/StudentReportPage';
import { ReportPage } from '../pages/ReportPage';

const ans = (questionNumber: number, over: Partial<StudentQuestionAnswerDto>): StudentQuestionAnswerDto => ({
  questionNumber,
  givenAnswer: 'A',
  correctOptions: 'A',
  isCorrect: true,
  isEmpty: false,
  earnedPoints: 10,
  maxPoints: 10,
  ...over,
});

const answers: StudentQuestionAnswerDto[] = [
  ans(1, { givenAnswer: 'C', correctOptions: 'C' }),
  ans(2, { givenAnswer: 'B', correctOptions: 'D', isCorrect: false, earnedPoints: 0 }),
  ans(3, { givenAnswer: 'Boş', correctOptions: 'E', isCorrect: false, isEmpty: true, earnedPoints: 0 }),
  ans(4, { givenAnswer: 'Çift', correctOptions: 'A', isCorrect: false, isMultiMark: true, earnedPoints: 0 }),
  ans(5, { givenAnswer: 'B', correctOptions: 'İptal', isCancelled: true }),
  ans(6, { givenAnswer: 'C', correctOptions: 'A,C' }),
  ans(7, { givenAnswer: '15', correctOptions: 'Klasik', isOpenEnded: true, earnedPoints: 15, maxPoints: 20 }),
];

const staffMember = (over: Partial<StaffMemberDto>): StaffMemberDto => ({
  id: 1,
  userId: 1,
  fullName: 'Ayşe Yılmaz',
  title: 'Dr. Öğr. Üyesi',
  email: 'a@selcuk.edu.tr',
  role: 'Responsible',
  assignedAt: '2026-01-01T00:00:00Z',
  ...over,
});

afterEach(() => vi.clearAllMocks());

describe('optical form rows', () => {
  it('classifies every test question and drops the classic ones', () => {
    const rows = buildOpticalRows(answers);
    expect(rows.map((r) => r.questionNumber)).toEqual([1, 2, 3, 4, 5, 6]);
    expect(rows.map((r) => r.status)).toEqual(['correct', 'wrong', 'empty', 'multi', 'cancelled', 'correct']);
    expect(rows[1]).toMatchObject({ marked: 'B', correct: ['D'] });
    expect(rows[2]).toMatchObject({ marked: null, correct: ['E'] });
    expect(rows[3]).toMatchObject({ marked: null, correct: ['A'] });
    expect(rows[4]).toMatchObject({ marked: 'B', correct: [] });
    expect(rows[5].correct).toEqual(['A', 'C']);
  });

  it('is shown for test and mixed exams only', () => {
    expect(hasOpticalForm('MultipleChoice', answers)).toBe(true);
    expect(hasOpticalForm('Mixed', answers)).toBe(true);
    expect(hasOpticalForm('OpenEnded', answers)).toBe(false);
    expect(hasOpticalForm('Mixed', [answers[6]])).toBe(false);
  });

  it('frames the correct answer and colours the student mark', () => {
    render(<OpticalAnswerSheet rows={buildOpticalRows(answers)} bookletType="B" />);
    expect(screen.getByText('B', { selector: 'strong' })).toBeInTheDocument();

    const q2 = screen.getByLabelText(/^Soru 2:/);
    expect(q2).toHaveAttribute('data-status', 'wrong');
    expect(q2.querySelector('[data-option="B"]')).toHaveAttribute('data-marked', 'true');
    expect(q2.querySelector('[data-option="B"]')!.className).toContain('bg-red-600');
    expect(q2.querySelector('[data-option="D"]')).toHaveAttribute('data-key', 'true');
    expect(q2.querySelector('[data-option="D"]')!.className).toContain('border-emerald-600');

    const q1 = screen.getByLabelText(/^Soru 1:/);
    expect(q1.querySelector('[data-option="C"]')!.className).toContain('bg-emerald-600');

    const q3 = screen.getByLabelText(/^Soru 3:/);
    expect(q3).toHaveAttribute('data-status', 'empty');
    expect(q3.className).toContain('bg-gray-100');
    expect(q3.querySelector('[data-marked]')).toBeNull();

    const q6 = screen.getByLabelText(/^Soru 6:/);
    expect(q6.querySelectorAll('[data-key]')).toHaveLength(2);
    expect(screen.queryByLabelText(/^Soru 7:/)).toBeNull();
  });
});

describe('signature block', () => {
  it('prints title and name with blank date and signature lines', () => {
    render(<SignatureBlock signers={signersFromStaff([staffMember({}), staffMember({ id: 2, fullName: 'Can Öz', role: 'Assistant' })])} />);
    const block = screen.getByTestId('report-signature');
    expect(within(block).getByText('Dr. Öğr. Üyesi Ayşe Yılmaz')).toBeInTheDocument();
    expect(within(block).queryByText(/Can Öz/)).toBeNull();
    expect(within(block).getByText('Tarih:')).toBeInTheDocument();
    expect(within(block).getByText('İmza:')).toBeInTheDocument();
  });

  it('leaves a line to fill in when there is no signer', () => {
    expect(signersFromStaff([])).toEqual([{ role: 'Dersin sorumlu öğretim elemanı', title: null, fullName: '' }]);
    expect(signerName({ role: 'x', title: '  ', fullName: 'Ali Veli' })).toBe('Ali Veli');
    render(<SignatureBlock signers={null} />);
    expect(screen.getByText('Unvan, Ad Soyad:')).toBeInTheDocument();
  });
});

const student = (over: Partial<StudentExamDetailDto>): StudentExamDetailDto => ({
  studentId: 11,
  studentNumber: '202100002',
  fullName: 'Mehmet Deneme',
  bookletType: 'B',
  correctCount: 2,
  incorrectCount: 1,
  emptyCount: 1,
  rawScore: 45,
  projectScore: 0,
  bonusScore: 0,
  manualAdjustment: 0,
  finalExamScore: 45,
  answers,
  multiMarkCount: 1,
  ...over,
});

const analysis = (over: Partial<ExamAnalysisResponse>): ExamAnalysisResponse =>
  ({
    examId: 5,
    offeringId: 7,
    courseCode: 'BM101',
    courseName: 'Programlama',
    academicYear: '2026-2027',
    examType: 'Midterm',
    evaluationType: 'Mixed',
    maxScore: 100,
    questionCount: 7,
    students: [student({}), student({ studentId: 12, studentNumber: '202100003', fullName: 'Başka Öğrenci' })],
    ...over,
  }) as ExamAnalysisResponse;

const offering = { id: 7, departmentName: 'Bilgisayar Mühendisliği', season: 'Fall', staff: [staffMember({})] } as unknown as OfferingDto;

const renderAt = (path: string, element: React.ReactNode, route: string) =>
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <MemoryRouter initialEntries={[path]}>
        <Routes>
          <Route path={route} element={element} />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  );

describe('student report page', () => {
  it('shows only the chosen student, the optical form of the test part and the signature', async () => {
    examsApi.getAnalysis.mockResolvedValue(analysis({}));
    offeringsApi.get.mockResolvedValue(offering);
    renderAt('/reports/exams/5/students/11', <StudentReportPage />, '/reports/exams/:examId/students/:studentId');

    expect(await screen.findByText('Öğrenci Sınav Raporu')).toBeInTheDocument();
    expect(examsApi.getAnalysis).toHaveBeenCalledWith(5, { studentId: 11 });
    expect(screen.getByText('Mehmet Deneme')).toBeInTheDocument();
    expect(screen.queryByText('Başka Öğrenci')).toBeNull();
    expect(screen.getByText('Optik form (test kısmı)')).toBeInTheDocument();
    expect(screen.getByTestId('optical-sheet')).toBeInTheDocument();
    expect(await screen.findByText('Dr. Öğr. Üyesi Ayşe Yılmaz')).toBeInTheDocument();
  });

  it('has no optical form for an open-ended exam or an absent student', async () => {
    examsApi.getAnalysis.mockResolvedValue(analysis({ evaluationType: 'OpenEnded' }));
    offeringsApi.get.mockResolvedValue(offering);
    const { unmount } = renderAt('/reports/exams/5/students/11', <StudentReportPage />, '/reports/exams/:examId/students/:studentId');
    expect(await screen.findByText('Öğrenci Sınav Raporu')).toBeInTheDocument();
    expect(screen.queryByTestId('optical-sheet')).toBeNull();
    expect(screen.getByTestId('report-signature')).toBeInTheDocument();
    unmount();

    examsApi.getAnalysis.mockResolvedValue(analysis({ evaluationType: 'MultipleChoice', students: [student({ finalExamScore: -1 })] }));
    renderAt('/reports/exams/5/students/11', <StudentReportPage />, '/reports/exams/:examId/students/:studentId');
    expect(await screen.findByText('Öğrenci sınava girmedi.')).toBeInTheDocument();
    expect(screen.queryByTestId('optical-sheet')).toBeNull();
  });
});

describe('report page', () => {
  it('ends every server report with its signers', async () => {
    reportsApi.get.mockResolvedValue({
      title: 'Bölüm Değerlendirme Raporu',
      header: [],
      sections: [{ heading: 'Özet', paragraphs: ['Metin'] }],
      fileBaseName: 'bolum',
      signers: [{ role: 'Bölüm Başkanı', title: 'Prof. Dr.', fullName: 'Zeynep Kaya' }],
    });
    renderAt('/reports/department/3?termId=1', <ReportPage />, '/reports/:kind/:id');

    const block = await screen.findByTestId('report-signature');
    expect(within(block).getByText('Bölüm Başkanı')).toBeInTheDocument();
    expect(within(block).getByText('Prof. Dr. Zeynep Kaya')).toBeInTheDocument();
  });
});

describe('exam report score list', () => {
  const examReport = (identified: boolean) => ({
    title: 'Sınav Başarı Analiz Raporu — Final',
    header: [],
    sections: [
      identified
        ? {
            heading: 'Öğrenci puanları',
            table: { columns: ['Sıra', 'Öğrenci No', 'Ad Soyad', 'Puan'], rows: [['1', '202100001', 'Ayşe Örnek', '90']] },
          }
        : {
            heading: 'Öğrenci puanları (kimlikler gizlenmiştir)',
            table: { columns: ['Öğrenci', 'Puan'], rows: [['Öğrenci 1', '90']] },
          },
    ],
    fileBaseName: identified ? 'BIL301_Final_Sinav_Raporu_Kimlikli' : 'BIL301_Final_Sinav_Raporu',
    signers: [],
  });

  it('is anonymous by default; unticking the box loads and downloads the list with identities', async () => {
    reportsApi.get.mockImplementation(async (_k: string, _id: number, _t: number | undefined, o?: { showIdentities?: boolean }) =>
      examReport(!!o?.showIdentities),
    );
    reportsApi.download.mockResolvedValue(undefined);
    renderAt('/reports/exam/5', <ReportPage />, '/reports/:kind/:id');

    const box = await screen.findByRole('checkbox', { name: 'Öğrenci kimliklerini gizle' });
    expect(box).toBeChecked();
    expect(screen.getByText('Öğrenci 1')).toBeInTheDocument();
    expect(reportsApi.get).toHaveBeenLastCalledWith('exam', 5, undefined, { showIdentities: false });

    fireEvent.click(box);
    expect(await screen.findByText('Ayşe Örnek')).toBeInTheDocument();
    expect(reportsApi.get).toHaveBeenLastCalledWith('exam', 5, undefined, { showIdentities: true });
    expect(screen.getByRole('checkbox', { name: 'Öğrenci kimliklerini gizle' })).not.toBeChecked();

    await waitFor(() => expect(screen.getByRole('button', { name: /Excel indir/ })).toBeEnabled());
    fireEvent.click(screen.getByRole('button', { name: /Excel indir/ }));
    await waitFor(() =>
      expect(reportsApi.download).toHaveBeenCalledWith('exam', 5, 'xlsx', 'BIL301_Final_Sinav_Raporu_Kimlikli', undefined, {
        showIdentities: true,
      }),
    );
  });

  it('is not offered on other reports', async () => {
    reportsApi.get.mockResolvedValue({
      title: 'Dönem Sonu Değerlendirme Raporu',
      header: [],
      sections: [{ heading: 'Özet', paragraphs: ['Metin'] }],
      fileBaseName: 'donem',
      signers: [],
    });
    renderAt('/reports/term/1', <ReportPage />, '/reports/:kind/:id');
    expect(await screen.findByText('Dönem Sonu Değerlendirme Raporu')).toBeInTheDocument();
    expect(screen.queryByRole('checkbox', { name: 'Öğrenci kimliklerini gizle' })).toBeNull();
    expect(reportsApi.get).toHaveBeenLastCalledWith('term', 1, undefined, undefined);
  });
});
