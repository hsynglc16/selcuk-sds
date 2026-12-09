import React, { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Bot, Check, ClipboardList, Pencil, Plus, X } from 'lucide-react';
import { aiApi, type ImprovementSuggestionDto, type SuggestionStatus } from '../../api/ai';
import { improvementApi } from '../../api/improvement';
import { extractErrorMessage } from '../../api/client';

const STATUS_LABELS: Record<SuggestionStatus, string> = {
  Draft: 'Taslak',
  Accepted: 'Kabul edildi',
  Edited: 'Düzenlenerek kabul edildi',
  Rejected: 'Reddedildi',
};

const STATUS_CLASS: Record<SuggestionStatus, string> = {
  Draft: 'bg-gray-100 text-gray-700',
  Accepted: 'bg-emerald-100 text-emerald-800',
  Edited: 'bg-blue-100 text-blue-800',
  Rejected: 'bg-red-100 text-red-700',
};

const METRIC_LABELS: Record<string, string> = {
  QuestionSuccessRate: 'soru başarısı',
  WrongOptionRate: 'yanlış şık oranı',
  OutcomeSuccessRate: 'çıktı başarısı',
};

interface Props {
  examId: number;
  offeringId: number;
}

/**
 * Yönerge §4 "İyileştirme önerileri": AI suggestions grounded in the computed analysis (each cites a question,
 * outcome and rate; inconsistent ones are dropped by the server). The instructor accepts, edits, rejects or writes an
 * own evaluation; an accepted suggestion can be recorded as a MÜDEK improvement action.
 */
export const ImprovementSuggestionsPanel: React.FC<Props> = ({ examId, offeringId }) => {
  const queryClient = useQueryClient();
  const [error, setError] = useState<string | null>(null);
  const [info, setInfo] = useState<string | null>(null);
  const [editing, setEditing] = useState<{ id: number; text: string } | null>(null);
  const [manualText, setManualText] = useState('');

  const key = ['improvement-suggestions', examId];
  const { data: suggestions = [], isLoading } = useQuery({ queryKey: key, queryFn: () => aiApi.listSuggestions(examId) });
  const refresh = () => queryClient.invalidateQueries({ queryKey: key });
  const onError = (err: unknown) => setError(extractErrorMessage(err, 'İşlem tamamlanamadı.'));

  const generate = useMutation({
    mutationFn: () => aiApi.generateSuggestions(examId),
    onSuccess: (res) => {
      setError(null);
      setInfo(
        `${res.generated} öneri üretildi (${res.model}${res.modelVersion ? ` ${res.modelVersion}` : ''}).` +
          (res.rejectedInconsistent > 0
            ? ` ${res.rejectedInconsistent} öneri analizle tutarsız olduğu için elendi.`
            : '')
      );
      refresh();
    },
    onError,
  });
  const review = useMutation({
    mutationFn: ({ s, action }: { s: ImprovementSuggestionDto; action: 'accept' | 'reject' }) =>
      action === 'accept' ? aiApi.accept(examId, s.id) : aiApi.reject(examId, s.id),
    onSuccess: refresh,
    onError,
  });
  const edit = useMutation({
    mutationFn: ({ id, text }: { id: number; text: string }) => aiApi.edit(examId, id, text),
    onSuccess: () => {
      setEditing(null);
      refresh();
    },
    onError,
  });
  const manual = useMutation({
    mutationFn: () => aiApi.addManual(examId, { text: manualText }),
    onSuccess: () => {
      setManualText('');
      refresh();
    },
    onError,
  });
  const toAction = useMutation({
    mutationFn: (s: ImprovementSuggestionDto) =>
      improvementApi.createAction(offeringId, {
        outcomeCode: s.relatedOutcomeCode ?? null,
        finding:
          s.relatedQuestionNumber != null
            ? `S${s.relatedQuestionNumber}${s.citedRate != null ? ` — %${s.citedRate} ${METRIC_LABELS[s.metric ?? ''] ?? ''}` : ''}`
            : s.relatedOutcomeCode
              ? `${s.relatedOutcomeCode}${s.citedRate != null ? ` — %${s.citedRate} başarı` : ''}`
              : 'Sınav analizi bulgusu',
        action: s.text,
        baselineRate: s.metric === 'OutcomeSuccessRate' ? (s.citedRate ?? null) : null,
        sourceSuggestionId: s.id,
      }),
    onSuccess: () => {
      setError(null);
      setInfo('Öneri MÜDEK önlemi olarak kaydedildi (Ders → Sürekli İyileştirme).');
      queryClient.invalidateQueries({ queryKey: ['improvement-actions', offeringId] });
    },
    onError,
  });

  return (
    <section className="bg-white rounded-2xl shadow-sm border border-gray-100 p-6 space-y-4 print:break-inside-avoid">
      <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-3">
        <div>
          <h2 className="text-sm font-bold text-gray-900 flex items-center gap-2">
            <Bot className="w-4 h-4 text-indigo-600" aria-hidden="true" /> İyileştirme Önerileri
          </h2>
          <p className="text-[11px] text-gray-500 mt-1">
            Yapay zekâ yalnızca öneride bulunur; her öneri ilgili soru, çıktı ve oranla gerekçelendirilir. Nihai karar
            öğretim elemanınındır, notlar değişmez.
          </p>
        </div>
        <button
          type="button"
          disabled={generate.isPending}
          onClick={() => generate.mutate()}
          className="px-4 py-2 rounded-xl bg-indigo-600 text-white text-xs font-semibold disabled:opacity-50 print:hidden"
        >
          {generate.isPending ? 'Öneriler hazırlanıyor…' : 'Yapay zekâ ile öneri üret'}
        </button>
      </div>
      {info && (
        <p role="status" className="text-xs text-emerald-700">
          {info}
        </p>
      )}
      {error && (
        <p role="alert" className="text-xs text-red-600">
          {error}
        </p>
      )}

      {isLoading ? (
        <p className="text-xs text-gray-500">Yükleniyor…</p>
      ) : suggestions.length === 0 ? (
        <p className="text-xs text-gray-500">Henüz öneri yok.</p>
      ) : (
        <ul className="space-y-3">
          {suggestions.map((s) => (
            <li key={s.id} className="border border-gray-100 rounded-xl p-4 space-y-2">
              <div className="flex flex-wrap items-center gap-2 text-[10px]">
                <span className={`px-2 py-0.5 rounded-full font-semibold ${STATUS_CLASS[s.status]}`}>
                  {STATUS_LABELS[s.status]}
                </span>
                <span className="px-2 py-0.5 rounded-full bg-gray-50 border border-gray-200">
                  {s.source === 'Ai' ? `Yapay zekâ${s.model ? ` · ${s.model}` : ''}` : 'Öğretim elemanı değerlendirmesi'}
                </span>
                {s.relatedQuestionNumber != null && (
                  <span className="px-2 py-0.5 rounded-full bg-gray-50 border border-gray-200">S{s.relatedQuestionNumber}</span>
                )}
                {s.relatedOutcomeCode && (
                  <span className="px-2 py-0.5 rounded-full bg-gray-50 border border-gray-200">{s.relatedOutcomeCode}</span>
                )}
                {s.citedRate != null && (
                  <span className="px-2 py-0.5 rounded-full bg-amber-50 border border-amber-200">
                    %{s.citedRate} {METRIC_LABELS[s.metric ?? ''] ?? ''}
                    {s.relatedOption ? ` (${s.relatedOption} şıkkı)` : ''}
                  </span>
                )}
              </div>
              {editing?.id === s.id ? (
                <div className="space-y-2">
                  <textarea
                    aria-label="Öneri metni"
                    value={editing.text}
                    onChange={(e) => setEditing({ id: s.id, text: e.target.value })}
                    className="w-full border border-gray-200 rounded-lg p-2 text-xs"
                    rows={3}
                  />
                  <div className="flex gap-2">
                    <button
                      type="button"
                      onClick={() => edit.mutate(editing)}
                      className="px-3 py-1 rounded-lg bg-[#F5C518] text-xs font-bold"
                    >
                      Kaydet
                    </button>
                    <button type="button" onClick={() => setEditing(null)} className="px-3 py-1 rounded-lg border text-xs">
                      Vazgeç
                    </button>
                  </div>
                </div>
              ) : (
                <p className="text-xs text-gray-800">{s.text}</p>
              )}
              {s.originalText && s.originalText !== s.text && (
                <p className="text-[10px] text-gray-400">Yapay zekânın ilk metni: {s.originalText}</p>
              )}
              <div className="flex flex-wrap gap-2 print:hidden">
                {s.source === 'Ai' && s.status === 'Draft' && (
                  <>
                    <button
                      type="button"
                      onClick={() => review.mutate({ s, action: 'accept' })}
                      className="px-2.5 py-1 rounded-lg border border-emerald-200 text-emerald-700 text-[11px] flex items-center gap-1"
                    >
                      <Check className="w-3 h-3" aria-hidden="true" /> Kabul et
                    </button>
                    <button
                      type="button"
                      onClick={() => setEditing({ id: s.id, text: s.text })}
                      className="px-2.5 py-1 rounded-lg border border-blue-200 text-blue-700 text-[11px] flex items-center gap-1"
                    >
                      <Pencil className="w-3 h-3" aria-hidden="true" /> Düzenle
                    </button>
                    <button
                      type="button"
                      onClick={() => review.mutate({ s, action: 'reject' })}
                      className="px-2.5 py-1 rounded-lg border border-red-200 text-red-700 text-[11px] flex items-center gap-1"
                    >
                      <X className="w-3 h-3" aria-hidden="true" /> Reddet
                    </button>
                  </>
                )}
                {(s.status === 'Accepted' || s.status === 'Edited' || s.source === 'Instructor') && (
                  <button
                    type="button"
                    disabled={toAction.isPending}
                    onClick={() => toAction.mutate(s)}
                    className="px-2.5 py-1 rounded-lg border border-gray-200 text-gray-700 text-[11px] flex items-center gap-1"
                  >
                    <ClipboardList className="w-3 h-3" aria-hidden="true" /> MÜDEK önlemi olarak kaydet
                  </button>
                )}
              </div>
            </li>
          ))}
        </ul>
      )}

      <div className="border-t border-gray-100 pt-3 space-y-2 print:hidden">
        <label htmlFor="manual-eval" className="text-xs font-semibold text-gray-700">
          Kendi değerlendirmeniz
        </label>
        <textarea
          id="manual-eval"
          value={manualText}
          onChange={(e) => setManualText(e.target.value)}
          rows={2}
          className="w-full border border-gray-200 rounded-lg p-2 text-xs"
          placeholder="Ör. Ağaç yapıları konusuna bir hafta daha ayrılacak."
        />
        <button
          type="button"
          disabled={manualText.trim().length < 3 || manual.isPending}
          onClick={() => manual.mutate()}
          className="px-3 py-1.5 rounded-lg border border-gray-200 text-xs font-semibold flex items-center gap-1 disabled:opacity-50"
        >
          <Plus className="w-3.5 h-3.5" aria-hidden="true" /> Değerlendirme ekle
        </button>
      </div>
    </section>
  );
};
