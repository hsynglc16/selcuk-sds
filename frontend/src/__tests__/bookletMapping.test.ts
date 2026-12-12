import { describe, expect, it } from 'vitest';
import { optionPermutation, suggestMapping, validateMapping } from '../lib/bookletMapping';
import type { ParsedQuestionDto } from '../api/ai';

const q = (number: number, text: string, opts: string[]): ParsedQuestionDto => ({
  number,
  text,
  options: { a: opts[0], b: opts[1], c: opts[2], d: opts[3], e: opts[4] },
  unreadable: false,
});

describe('booklet mapping suggestion (madde 9)', () => {
  const a = [
    q(1, 'Türkiyenin başkenti neresidir', ['Ankara', 'İstanbul', 'İzmir', 'Konya', 'Bursa']),
    q(2, 'İki artı iki kaç eder', ['üç', 'dört', 'beş', 'altı', 'yedi']),
  ];
  const b = [
    q(1, 'İki artı iki kaç eder?', ['dört', 'üç', 'beş', 'altı', 'yedi']),
    q(2, 'Türkiye’nin başkenti neresidir?', ['Konya', 'Ankara', 'İstanbul', 'İzmir', 'Bursa']),
  ];

  it('finds reordered questions and shuffled options', () => {
    const { rows, uncertain } = suggestMapping('B', 2, a, b);
    expect(rows[0]).toMatchObject({ questionNumber: 1, canonicalQuestionNumber: 2, optionMap: 'BACDE' });
    expect(rows[1]).toMatchObject({ questionNumber: 2, canonicalQuestionNumber: 1, optionMap: 'DABCE' });
    expect(uncertain).toEqual([]);
  });

  it('keeps option maps valid permutations', () => {
    expect(optionPermutation(b[0], a[1])).toBe('BACDE');
  });

  it('flags duplicate targets', () => {
    const errors = validateMapping(
      [
        { bookletType: 'B', questionNumber: 1, canonicalQuestionNumber: 1, optionMap: 'ABCDE' },
        { bookletType: 'B', questionNumber: 2, canonicalQuestionNumber: 1, optionMap: 'ABCDE' },
      ],
      2,
    );
    expect(errors.length).toBeGreaterThan(0);
  });
});
