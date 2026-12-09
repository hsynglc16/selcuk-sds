import { describe, expect, it } from 'vitest';
import { courseKind } from '../lib/bologna';

describe('courseKind', () => {
  it('marks YÖK common compulsory courses by name', () => {
    expect(courseKind('TÜRK DİLİ I', 'Compulsory')).toBe('Common');
    expect(courseKind('ATATÜRK İLKELERİ VE İNKILAP TARİHİ-1', 'Compulsory')).toBe('Common');
    expect(courseKind('YABANCI DİL-2', 'Compulsory')).toBe('Common');
  });

  it('keeps other compulsory, elective and unknown courses', () => {
    expect(courseKind('MATEMATİK-1', 'Compulsory')).toBe('Compulsory');
    expect(courseKind('SOSYAL İNGİLİZCE', 'Elective')).toBe('Elective');
    expect(courseKind('VERİ BİLİMİ', null)).toBe('Unknown');
  });
});
