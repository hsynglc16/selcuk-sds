import { describe, expect, it, vi } from 'vitest';
import { render, screen, fireEvent } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { planWeightTotal, validatePlan, type SaveAssessmentComponent } from '../api/assessment';

vi.mock('../api/assessment', async (orig) => {
  const actual = await orig<typeof import('../api/assessment')>();
  return {
    ...actual,
    assessmentApi: {
      ...actual.assessmentApi,
      getPlan: vi.fn().mockResolvedValue({
        offeringId: 4,
        updatedAt: '2026-12-09T00:00:00Z',
        letterGradeRanges: [],
        components: [
          { id: 1, name: 'Vize', type: 'Midterm', weight: 40, replacesComponentId: null, orderNo: 1, isExamBacked: true, examId: 3, examCompleted: true, hasScores: true },
          { id: 2, name: 'Final', type: 'Final', weight: 60, replacesComponentId: null, orderNo: 2, isExamBacked: true, examId: 4, examCompleted: true, hasScores: true },
          { id: 3, name: 'Bütünleme', type: 'Makeup', weight: 0, replacesComponentId: 2, orderNo: 3, isExamBacked: true, examId: null, examCompleted: false, hasScores: false },
        ],
      }),
      savePlan: vi.fn(),
    },
  };
});

import { AssessmentPlanEditor } from '../components/assessment/AssessmentPlanEditor';

const c = (name: string, type: SaveAssessmentComponent['type'], weight: number, replacesIndex: number | null = null): SaveAssessmentComponent => ({
  id: null,
  name,
  type,
  weight,
  replacesIndex,
});

describe('assessment plan rules (client mirror)', () => {
  it('accepts weights that total 100 and ignores the makeup weight', () => {
    const plan = [c('Vize', 'Midterm', 30), c('Quiz 1', 'Quiz', 10), c('Proje', 'Project', 10), c('Final', 'Final', 50), c('Bütünleme', 'Makeup', 0, 3)];
    expect(planWeightTotal(plan)).toBe(100);
    expect(validatePlan(plan)).toEqual([]);
  });

  it('reports a wrong total, duplicate names and a makeup without a final', () => {
    const errors = validatePlan([c('Vize', 'Midterm', 40), c('vize', 'Quiz', 10), c('Büt', 'Makeup', 0, null)]);
    expect(errors.some((e) => e.includes('100'))).toBe(true);
    expect(errors.some((e) => e.includes('birden fazla'))).toBe(true);
    expect(errors.some((e) => e.includes('final'))).toBe(true);
  });
});

describe('AssessmentPlanEditor', () => {
  const renderEditor = (canEdit: boolean) =>
    render(
      <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
        <AssessmentPlanEditor offeringId={4} canEdit={canEdit} />
      </QueryClientProvider>,
    );

  it('shows the plan read-only for users who cannot edit', async () => {
    renderEditor(false);
    expect(await screen.findByText('Vize')).toBeInTheDocument();
    expect(screen.getByText('Final yerine geçer')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /Planı düzenle/ })).toBeNull();
  });

  it('blocks saving until weights total 100', async () => {
    renderEditor(true);
    fireEvent.click(await screen.findByRole('button', { name: /Planı düzenle/ }));
    fireEvent.click(screen.getByRole('button', { name: /Bileşen ekle/ }));
    fireEvent.change(screen.getByLabelText('4. bileşen adı'), { target: { value: 'Proje' } });
    fireEvent.change(screen.getByLabelText('Proje ağırlığı'), { target: { value: '20' } });
    expect(screen.getByRole('button', { name: /Planı kaydet/ })).toBeDisabled();
    expect(screen.getByRole('alert')).toHaveTextContent('şu an 120');
    fireEvent.change(screen.getByLabelText('Vize ağırlığı'), { target: { value: '20' } });
    expect(screen.getByRole('button', { name: /Planı kaydet/ })).toBeEnabled();
  });
});

describe('grouped plan validation (madde 7)', () => {
  const g = (name: string, type: SaveAssessmentComponent['type'], weight: number, extra: Partial<SaveAssessmentComponent> = {}): SaveAssessmentComponent => ({
    id: null, name, type, weight, replacesIndex: null, parentIndex: null, groupWeight: 0, ...extra,
  });

  it('accepts midterm group 70/20/10 at 40% and a capped bonus', () => {
    const plan = [
      g('Vize', 'Midterm', 40, { groupWeight: 70 }),
      g('Final', 'Final', 60),
      g('Proje', 'Project', 0, { parentIndex: 0, groupWeight: 20 }),
      g('Quiz', 'Quiz', 0, { parentIndex: 0, groupWeight: 10 }),
      g('Bonus', 'Bonus', 0),
    ];
    expect(validatePlan(plan, 5)).toEqual([]);
    expect(planWeightTotal(plan)).toBe(100);
  });

  it('rejects a group whose in-group weights do not sum to 100', () => {
    const plan = [
      g('Vize', 'Midterm', 40, { groupWeight: 70 }),
      g('Final', 'Final', 60),
      g('Proje', 'Project', 0, { parentIndex: 0, groupWeight: 20 }),
    ];
    expect(validatePlan(plan, 5).some((e) => e.includes('grup içi ağırlıkların toplamı 100'))).toBe(true);
  });
});
