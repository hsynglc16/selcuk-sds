// src/components/OutcomeMappingStep.tsx
import React, { useState } from 'react';
import { Bot } from 'lucide-react';
import {
  shareTotals,
  toggleQuestion,
  type LinkState,
  type MappingState,
  type OutcomeRelation,
} from '../lib/outcomeMapping';
import { aiApi, type SuggestOutcomeMappingResponse } from '../api/ai';
import { extractErrorMessage } from '../api/client';
import type { LearningOutcomeDto } from '../types';

interface Props {
  outcomes: LearningOutcomeDto[];
  mappings: MappingState;
  questionCount: number;
  onChange: (next: MappingState) => void;
  links?: LinkState;
  onLinksChange?: (next: LinkState) => void;
  /** Enables the AI suggestion (yönerge §4); question texts come from a parsed question file, if any. */
  examId?: number;
  questionTexts?: Record<number, string>;
}

/**
 * Wizard step 5: outcomes come from the offering's pinned version and are read-only; question mapping, relation
 * (primary/secondary) and point share are edited here. AI suggestions only fill this draft; nothing is saved until
 * the exam is completed, so each suggestion can be accepted, edited or removed.
 */
export const OutcomeMappingStep: React.FC<Props> = ({
  outcomes,
  mappings,
  questionCount,
  onChange,
  links = {},
  onLinksChange,
  examId,
  questionTexts = {},
}) => {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [suggestion, setSuggestion] = useState<SuggestOutcomeMappingResponse | null>(null);

  if (outcomes.length === 0) {
    return (
      <div className="rounded-xl border border-amber-200 bg-amber-50 px-4 py-3 text-xs text-amber-900">
        Bu dersin öğrenme çıktısı tanımlı değil, bölüm başkanınıza başvurun.
      </div>
    );
  }

  const totals = shareTotals(mappings, links);
  const overQuestions = Object.entries(totals)
    .filter(([, t]) => t > 100.0001)
    .map(([q]) => `S${q}`);

  const setLink = (outcomeId: number, q: number, patch: Partial<{ relation: OutcomeRelation; share: number }>) => {
    if (!onLinksChange) return;
    const current = links[outcomeId]?.[q] ?? { relation: 'Primary' as OutcomeRelation, share: 100 };
    onLinksChange({ ...links, [outcomeId]: { ...(links[outcomeId] ?? {}), [q]: { ...current, ...patch } } });
  };

  const suggest = async () => {
    if (!examId) return;
    setBusy(true);
    setError(null);
    try {
      const questions = Array.from({ length: questionCount }, (_, i) => ({
        number: i + 1,
        text: questionTexts[i + 1] ?? null,
      }));
      const res = await aiApi.suggestOutcomeMapping(examId, questions);
      setSuggestion(res);
      const nextMap: MappingState = Object.fromEntries(outcomes.map((o) => [o.id, [] as number[]]));
      const nextLinks: LinkState = Object.fromEntries(outcomes.map((o) => [o.id, {}]));
      for (const s of res.suggestions) {
        for (const l of s.outcomes) {
          if (!nextMap[l.learningOutcomeId]) continue;
          nextMap[l.learningOutcomeId] = [...nextMap[l.learningOutcomeId], s.questionNumber].sort((a, b) => a - b);
          nextLinks[l.learningOutcomeId][s.questionNumber] = { relation: l.relation, share: l.share };
        }
      }
      onChange(nextMap);
      onLinksChange?.(nextLinks);
    } catch (err) {
      setError(extractErrorMessage(err, 'Yapay zekâ önerisi alınamadı.'));
    } finally {
      setBusy(false);
    }
  };

  const rationale = (outcomeId: number, q: number) =>
    suggestion?.suggestions.find((s) => s.questionNumber === q)?.outcomes.find((o) => o.learningOutcomeId === outcomeId)
      ?.rationale;

  return (
    <div className="space-y-4">
      {examId && (
        <div className="border border-indigo-200 bg-indigo-50/50 rounded-xl p-4 space-y-2">
          <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-2">
            <p className="text-xs font-semibold text-gray-900 flex items-center gap-2">
              <Bot className="w-4 h-4 text-indigo-600" aria-hidden="true" />
              Yapay zekâ soru–çıktı eşleştirmesi önersin
            </p>
            <button
              type="button"
              disabled={busy || Object.keys(questionTexts).length === 0}
              onClick={suggest}
              className="px-3 py-1.5 rounded-lg bg-indigo-600 text-white text-xs font-semibold disabled:opacity-50"
            >
              {busy ? 'Öneri hazırlanıyor…' : 'Yapay zekâ ile öner'}
            </button>
          </div>
          <p className="text-[11px] text-gray-600">
            Öneri aşağıdaki eşleştirmeye taslak olarak yazılır; ilişkiyi, puan payını değiştirebilir veya soruyu
            kaldırabilirsiniz. Sınavı tamamlayana kadar hiçbir şey kaydedilmez.
            {Object.keys(questionTexts).length === 0 &&
              ' Öneri için soru metinleri gerekir: önce Cevap Anahtarı adımında soru dosyasını yapay zekâ ile ayrıştırıp taslağı aktarın.'}
          </p>
          {suggestion && (
            <p className="text-[11px] text-gray-500">
              Model: {suggestion.model}
              {suggestion.modelVersion ? ` (${suggestion.modelVersion})` : ''}
              {suggestion.warnings.length > 0 && ` · ${suggestion.warnings.join(' ')}`}
            </p>
          )}
          {error && (
            <p role="alert" className="text-xs text-red-600">
              {error}
            </p>
          )}
        </div>
      )}

      {overQuestions.length > 0 && (
        <p role="alert" className="text-xs text-red-600">
          Bir sorunun çıktılara dağıtılan payları toplamı %100&apos;ü aşamaz (çift sayım): {overQuestions.join(', ')}
        </p>
      )}

      {outcomes.map((o) => {
        const mapped = mappings[o.id] ?? [];
        return (
          <div key={o.id} className="border border-gray-200 rounded-xl p-4 space-y-3 bg-gray-50/40">
            <p className="text-xs text-gray-800">
              <span className="font-bold text-gray-900 mr-1.5">{o.code}</span>
              {o.description}
            </p>
            <div className="flex flex-wrap gap-1.5" role="group" aria-label={`${o.code} için sorular`}>
              {Array.from({ length: questionCount }, (_, i) => i + 1).map((qNo) => {
                const on = mapped.includes(qNo);
                return (
                  <button
                    key={qNo}
                    type="button"
                    aria-pressed={on}
                    aria-label={`${o.code} – S${qNo}`}
                    onClick={() => onChange(toggleQuestion(mappings, o.id, qNo))}
                    className={`px-2.5 py-1 rounded-lg text-[11px] font-semibold focus:outline-none focus-visible:ring-2 focus-visible:ring-[#F5C518] focus-visible:ring-offset-1 ${
                      on ? 'bg-[#F5C518] text-gray-900' : 'bg-white border border-gray-200 text-gray-500'
                    }`}
                  >
                    S{qNo}
                  </button>
                );
              })}
            </div>
            {onLinksChange && mapped.length > 0 && (
              <div className="space-y-1">
                {mapped.map((q) => {
                  const link = links[o.id]?.[q];
                  const why = rationale(o.id, q);
                  return (
                    <div key={q} className="flex flex-wrap items-center gap-2 text-[11px]">
                      <span className="font-semibold w-8">S{q}</span>
                      <select
                        aria-label={`${o.code} S${q} ilişki`}
                        value={link?.relation ?? 'Primary'}
                        onChange={(e) => setLink(o.id, q, { relation: e.target.value as OutcomeRelation })}
                        className="px-1.5 py-0.5 border border-gray-200 rounded bg-white"
                      >
                        <option value="Primary">Birincil</option>
                        <option value="Secondary">İkincil</option>
                      </select>
                      <label className="flex items-center gap-1">
                        Pay %
                        <input
                          type="number"
                          min={0}
                          max={100}
                          aria-label={`${o.code} S${q} puan payı`}
                          value={link?.share ?? ''}
                          placeholder="eşit"
                          onChange={(e) =>
                            e.target.value === ''
                              ? onLinksChange({
                                  ...links,
                                  [o.id]: Object.fromEntries(
                                    Object.entries(links[o.id] ?? {}).filter(([k]) => Number(k) !== q)
                                  ),
                                })
                              : setLink(o.id, q, { share: Math.max(0, Math.min(100, Number(e.target.value))) })
                          }
                          className="w-16 px-1.5 py-0.5 border border-gray-200 rounded"
                        />
                      </label>
                      {why && <span className="text-gray-500 italic">AI: {why}</span>}
                    </div>
                  );
                })}
              </div>
            )}
          </div>
        );
      })}
    </div>
  );
};
