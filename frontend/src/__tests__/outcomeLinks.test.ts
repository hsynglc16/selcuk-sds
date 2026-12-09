import { describe, expect, it } from 'vitest';
import { buildMappingPayload, shareTotals, toLinkState } from '../lib/outcomeMapping';
import type { LearningOutcomeDto } from '../types';

const outcomes: LearningOutcomeDto[] = [
  {
    id: 1,
    code: 'ÖÇ1',
    orderNo: 1,
    description: 'a',
    mappedQuestionNumbers: [3],
    questionLinks: [{ questionNumber: 3, relation: 'Primary', share: 60, isDefaultShare: false }],
  },
  {
    id: 2,
    code: 'ÖÇ2',
    orderNo: 2,
    description: 'b',
    mappedQuestionNumbers: [3, 4],
    questionLinks: [
      { questionNumber: 3, relation: 'Secondary', share: 40, isDefaultShare: false },
      { questionNumber: 4, relation: 'Primary', share: 100, isDefaultShare: true },
    ],
  },
];

describe('question–outcome links', () => {
  it('keeps only explicit (non-default) links from the server', () => {
    expect(toLinkState(outcomes)).toEqual({
      1: { 3: { relation: 'Primary', share: 60 } },
      2: { 3: { relation: 'Secondary', share: 40 } },
    });
  });

  it('sums explicit shares per question to detect double counting', () => {
    const links = toLinkState(outcomes);
    expect(shareTotals({ 1: [3], 2: [3, 4] }, links)).toEqual({ 3: 100 });
    expect(shareTotals({ 1: [3], 2: [3] }, { ...links, 1: { 3: { relation: 'Primary', share: 80 } } })[3]).toBe(120);
  });

  it('sends links only for mapped questions and omits them when there are none', () => {
    const links = { ...toLinkState(outcomes), 1: { 3: { relation: 'Primary' as const, share: 60 }, 5: { relation: 'Primary' as const, share: 100 } } };
    const payload = buildMappingPayload(outcomes, { 1: [3], 2: [4] }, 10, links);
    expect(payload[0]).toEqual({
      learningOutcomeId: 1,
      mappedQuestionNumbers: [3],
      questionLinks: [{ questionNumber: 3, relation: 'Primary', share: 60 }],
    });
    expect(payload[1]).toEqual({ learningOutcomeId: 2, mappedQuestionNumbers: [4] });
  });
});
