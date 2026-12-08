// src/__tests__/outcomeMapping.test.ts
import { describe, expect, it } from 'vitest';
import { buildMappingPayload, mergeMappingState } from '../lib/outcomeMapping';
import type { LearningOutcomeDto } from '../types';

const outcome = (id: number, orderNo: number, mapped: number[] = []): LearningOutcomeDto => ({
  id,
  code: `DÖÇ${orderNo}`,
  orderNo,
  description: `Çıktı ${orderNo}`,
  mappedQuestionNumbers: mapped,
});

describe('buildMappingPayload', () => {
  it('her çıktı için çıktı sırasında bir kayıt üretir, eşlemesi olmayanlar boş dizi alır', () => {
    const outcomes = [outcome(12, 1), outcome(11, 2), outcome(13, 3)];
    expect(buildMappingPayload(outcomes, { 11: [2], 12: [1] }, 5)).toEqual([
      { learningOutcomeId: 12, mappedQuestionNumbers: [1] },
      { learningOutcomeId: 11, mappedQuestionNumbers: [2] },
      { learningOutcomeId: 13, mappedQuestionNumbers: [] },
    ]);
  });

  it('soru numaralarını 1..soru sayısı aralığına kırpar, sıralar ve tekrarları atar', () => {
    const outcomes = [outcome(11, 1)];
    expect(buildMappingPayload(outcomes, { 11: [5, 0, 3, 3, 1, 9, -2] }, 4)).toEqual([
      { learningOutcomeId: 11, mappedQuestionNumbers: [1, 3] },
    ]);
  });

  it('çıktı listesinde olmayan id’leri göndermez', () => {
    expect(buildMappingPayload([outcome(11, 1)], { 11: [1], 99: [2] }, 3)).toEqual([
      { learningOutcomeId: 11, mappedQuestionNumbers: [1] },
    ]);
  });

  it('çıktı yoksa boş dizi döner', () => {
    expect(buildMappingPayload([], { 11: [1] }, 3)).toEqual([]);
  });
});

describe('mergeMappingState', () => {
  it('boş durumdan sunucudaki eşlemeleri sıralı olarak alır', () => {
    expect(mergeMappingState({}, [outcome(11, 1, [3, 1]), outcome(12, 2)])).toEqual({ 11: [1, 3], 12: [] });
  });

  it('hâlâ var olan çıktıların yerel düzenlemelerini korur', () => {
    const prev = { 11: [2, 4], 12: [] };
    expect(mergeMappingState(prev, [outcome(11, 1, [1]), outcome(12, 2, [5])])).toEqual({ 11: [2, 4], 12: [] });
  });

  it('yeni çıktıları sunucudan başlatır, kaybolan çıktıları atar', () => {
    const prev = { 11: [2], 12: [3] };
    expect(mergeMappingState(prev, [outcome(11, 1, [1]), outcome(21, 2, [4])])).toEqual({ 11: [2], 21: [4] });
  });
});
