// src/__tests__/outcomeMappingStep.test.tsx
import { describe, expect, it, vi } from 'vitest';
import { render, screen, fireEvent, waitFor, within } from '@testing-library/react';
import { OutcomeMappingStep } from '../components/OutcomeMappingStep';
import { aiApi } from '../api/ai';
import type { LearningOutcomeDto } from '../types';

describe('Sınav sihirbazı 5. adım (OutcomeMappingStep)', () => {
  const outcomes: LearningOutcomeDto[] = [
    { id: 11, code: 'DÖÇ1', orderNo: 1, description: 'Limit ve süreklilik kavramlarını açıklar.', mappedQuestionNumbers: [1] },
  ];

  it('Çıktı metni salt okunurdur: metin kutusu, ekleme ve silme yoktur', () => {
    render(<OutcomeMappingStep outcomes={outcomes} mappings={{ 11: [1] }} questionCount={3} onChange={() => {}} />);
    expect(screen.getByText('Limit ve süreklilik kavramlarını açıklar.')).toBeInTheDocument();
    expect(screen.queryByRole('textbox')).toBeNull();
    expect(screen.queryByRole('button', { name: /çıktı ekle|sil/i })).toBeNull();
  });

  it('Soru düğmesi eşlemeyi değiştirir', () => {
    let next: Record<number, number[]> | null = null;
    render(<OutcomeMappingStep outcomes={outcomes} mappings={{ 11: [1] }} questionCount={3} onChange={(m) => (next = m)} />);
    fireEvent.click(screen.getByRole('button', { name: 'DÖÇ1 – S2' }));
    expect(next).toEqual({ 11: [1, 2] });
  });

  it('İşaretli soruya tekrar basmak eşlemeyi kaldırır', () => {
    let next: Record<number, number[]> | null = null;
    render(<OutcomeMappingStep outcomes={outcomes} mappings={{ 11: [1, 2] }} questionCount={3} onChange={(m) => (next = m)} />);
    fireEvent.click(screen.getByRole('button', { name: 'DÖÇ1 – S1' }));
    expect(next).toEqual({ 11: [2] });
  });

  it('Her çıktının soru düğmeleri çıktı koduyla adlandırılmış bir grup içindedir', () => {
    render(<OutcomeMappingStep outcomes={outcomes} mappings={{ 11: [1] }} questionCount={3} onChange={() => {}} />);
    const group = screen.getByRole('group', { name: 'DÖÇ1 için sorular' });
    expect(within(group).getAllByRole('button')).toHaveLength(3);
  });

  it('Soru düğmeleri erişilebilirdir: ad çıktı kodunu içerir, aria-pressed eşlemeyi yansıtır', () => {
    const two: LearningOutcomeDto[] = [
      ...outcomes,
      { id: 12, code: 'DÖÇ2', orderNo: 2, description: 'Türev alır.', mappedQuestionNumbers: [] },
    ];
    render(<OutcomeMappingStep outcomes={two} mappings={{ 11: [1], 12: [3] }} questionCount={3} onChange={() => {}} />);
    const buttons = screen.getAllByRole('button');
    expect(buttons).toHaveLength(6);
    for (const b of buttons) expect(b).toHaveAttribute('aria-pressed');
    expect(screen.getByRole('button', { name: 'DÖÇ1 – S1' })).toHaveAttribute('aria-pressed', 'true');
    expect(screen.getByRole('button', { name: 'DÖÇ1 – S3' })).toHaveAttribute('aria-pressed', 'false');
    expect(screen.getByRole('button', { name: 'DÖÇ2 – S3' })).toHaveAttribute('aria-pressed', 'true');
    expect(screen.getByRole('button', { name: 'DÖÇ2 – S1' })).toHaveAttribute('aria-pressed', 'false');
  });

  it('Yüklenen sınav kağıdından soru metinlerini okur ve yapay zekâ önerisini etkinleştirir', async () => {
    const spy = vi.spyOn(aiApi, 'parseQuestionFile').mockResolvedValue({
      examId: 7,
      fileName: 'final.pdf',
      model: 'test',
      questions: [
        { number: 1, text: 'Limiti hesaplayın.', options: {}, unreadable: false },
        { number: 2, text: null, options: {}, unreadable: true },
      ],
      warnings: [],
    });
    let texts: Record<number, string> = {};
    const { rerender } = render(
      <OutcomeMappingStep outcomes={outcomes} mappings={{}} questionCount={3} onChange={() => {}} examId={7}
        questionTexts={texts} onQuestionTextsChange={(t) => (texts = t)} />
    );
    expect(screen.getByRole('button', { name: 'Yapay zekâ ile öner' })).toBeDisabled();

    const file = new File(['%PDF'], 'final.pdf', { type: 'application/pdf' });
    fireEvent.change(screen.getByLabelText('Sınav kağıdı'), { target: { files: [file] } });
    fireEvent.click(screen.getByRole('button', { name: 'Soruları oku' }));

    await waitFor(() => expect(texts).toEqual({ 1: 'Limiti hesaplayın.' }));
    expect(spy).toHaveBeenCalledWith(7, file);
    expect(await screen.findByText(/Kağıtta 2 soru bulundu, soru sayısı 3/)).toBeInTheDocument();

    rerender(
      <OutcomeMappingStep outcomes={outcomes} mappings={{}} questionCount={3} onChange={() => {}} examId={7}
        questionTexts={texts} onQuestionTextsChange={(t) => (texts = t)} />
    );
    expect(screen.getByRole('button', { name: 'Yapay zekâ ile öner' })).toBeEnabled();
    spy.mockRestore();
  });

  it('Çıktı yoksa bölüm başkanına yönlendiren mesaj görünür', () => {
    render(<OutcomeMappingStep outcomes={[]} mappings={{}} questionCount={3} onChange={() => {}} />);
    expect(screen.getByText(/öğrenme çıktısı tanımlı değil, bölüm başkanınıza başvurun/i)).toBeInTheDocument();
  });
});
