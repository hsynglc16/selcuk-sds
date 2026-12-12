import React, { useEffect, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { adminApi, extractErrorMessage, termsApi } from '../api/client';
import type { LetterGradeRangeDto } from '../types';

/** Faculty grading policy: exam weights (Dekanlık only; moved from the former admin page). */
export const GradingRulesPanel: React.FC = () => {
  const queryClient = useQueryClient();

  const { data: gradingRule } = useQuery({
    queryKey: ['grading-rules'],
    queryFn: () => adminApi.getGradingRules(),
  });

  const [midtermWeight, setMidtermWeight] = useState<number>(40);
  const [finalWeight, setFinalWeight] = useState<number>(60);
  const [passThreshold, setPassThreshold] = useState<number>(50);
  const [outcomeThreshold, setOutcomeThreshold] = useState<number>(50);
  const [ranges, setRanges] = useState<LetterGradeRangeDto[]>([]);
  const [effectiveTermId, setEffectiveTermId] = useState<number | ''>('');
  const { data: terms = [] } = useQuery({ queryKey: ['terms'], queryFn: () => termsApi.list() });
  const { data: history = [] } = useQuery({ queryKey: ['grading-rules-history'], queryFn: () => adminApi.gradingRuleHistory() });
  const openTerms = terms.filter((t) => t.status === 'Draft' || t.status === 'Active');
  const [gradingSavedMsg, setGradingSavedMsg] = useState<string | null>(null);
  const [gradingError, setGradingError] = useState<string | null>(null);

  useEffect(() => {
    if (gradingRule) {
      setMidtermWeight(gradingRule.midtermWeight);
      setFinalWeight(gradingRule.finalWeight);
      setPassThreshold(gradingRule.passThreshold ?? 50);
      setOutcomeThreshold(gradingRule.outcomeSuccessThreshold ?? 50);
      setRanges(gradingRule.letterGradeRanges);
    }
  }, [gradingRule]);

  const weightSum = Number(midtermWeight || 0) + Number(finalWeight || 0);
  const isWeightValid = weightSum === 100;

  const saveGradingMutation = useMutation({
    mutationFn: () =>
      adminApi.updateGradingRules({
        schemeName: gradingRule?.schemeName || 'AA – BA – BB – CB – CC – DC – FF',
        midtermWeight: Number(midtermWeight),
        finalWeight: Number(finalWeight),
        makeupWeight: Number(finalWeight),
        letterGradeRanges: ranges.length ? ranges : undefined,
        passThreshold: Number(passThreshold),
        outcomeSuccessThreshold: Number(outcomeThreshold),
        effectiveFromTermId: effectiveTermId === '' ? null : Number(effectiveTermId),
      }),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['grading-rules'] });
      queryClient.invalidateQueries({ queryKey: ['grading-rules-history'] });
      setGradingError(null);
      setGradingSavedMsg('Notlandırma yönetmeliği başarıyla kaydedildi.');
      setTimeout(() => setGradingSavedMsg(null), 3500);
    },
    onError: (err) => {
      setGradingError(extractErrorMessage(err, 'Notlandırma yönetmeliği güncellenemedi.'));
    },
  });

  return (
            <div>
              <h2 className="text-2xl font-bold text-gray-900">Notlandırma Yönetmeliği</h2>
              <p className="text-xs text-gray-500 mt-1 mb-6">
                Vize, final ve bütünleme sınavlarının final notunu nasıl etkilediğini yapılandırın.
              </p>

              {gradingSavedMsg && (
                <div className="mb-5 rounded-xl bg-emerald-50 border border-emerald-200 px-4 py-3 text-xs text-emerald-800 font-medium">
                  {gradingSavedMsg}
                </div>
              )}

              {gradingError && (
                <div className="mb-5 rounded-xl bg-red-50 border border-red-200 px-4 py-3 text-xs text-red-700">
                  {gradingError}
                </div>
              )}

              <div className="grid grid-cols-1 md:grid-cols-2 gap-6">
                {/* Sol Kart: Notlandırma Şeması */}
                <div className="bg-white rounded-2xl border border-gray-100 shadow-xs p-7">
                  <h3 className="text-base font-bold text-gray-900 mb-6">Notlandırma Şeması</h3>

                  <div>
                    <div className="text-xs font-semibold text-gray-600 mb-2">Seçili Şema</div>
                    <div className="rounded-2xl bg-gray-50/80 border border-gray-200 px-4 py-3.5 text-xs font-medium text-gray-900">
                      {gradingRule?.schemeName || 'AA – BA – BB – CB – CC – DC – FF'}
                    </div>
                  </div>

                  <div className="mt-6">
                    <div className="text-xs font-semibold text-gray-600 mb-2.5">Not Ölçeği</div>
                    <div className="flex flex-wrap gap-2">
                      {['AA', 'BA', 'BB', 'CB', 'CC', 'DC', 'FF'].map((letter) => (
                        <span
                          key={letter}
                          className="px-3.5 py-1.5 rounded-full bg-gray-50 border border-gray-200 text-xs font-medium text-gray-800"
                        >
                          {letter}
                        </span>
                      ))}
                    </div>
                  </div>
                </div>

                {/* Sağ Kart: Sınav Ağırlıkları */}
                <div className="bg-white rounded-2xl border border-gray-100 shadow-xs p-7">
                  <h3 className="text-base font-bold text-gray-900 mb-6">Sınav Ağırlıkları</h3>

                  <div className="space-y-4">
                    {/* Vize Ağırlığı */}
                    <div className="flex items-center justify-between gap-4">
                      <label className="text-xs font-bold text-gray-900">Vize Ağırlığı</label>
                      <div className="flex items-center gap-2">
                        <input
                          type="number"
                          min={0}
                          max={100}
                          value={midtermWeight}
                          onChange={(e) => setMidtermWeight(Number(e.target.value))}
                          className="w-20 rounded-2xl border border-gray-200 bg-gray-50/70 px-3.5 py-2.5 text-xs font-semibold text-gray-900 focus:outline-none focus:ring-2 focus:ring-[#F5C518]"
                        />
                        <span className="text-xs font-semibold text-gray-600">%</span>
                        <span className="w-3.5 h-3.5 rounded-full border-2 border-[#F5C518] bg-amber-50 shrink-0" />
                      </div>
                    </div>

                    {/* Final Ağırlığı */}
                    <div className="flex items-center justify-between gap-4">
                      <label className="text-xs font-bold text-gray-900">Final Ağırlığı</label>
                      <div className="flex items-center gap-2">
                        <input
                          type="number"
                          min={0}
                          max={100}
                          value={finalWeight}
                          onChange={(e) => setFinalWeight(Number(e.target.value))}
                          className="w-20 rounded-2xl border border-gray-200 bg-gray-50/70 px-3.5 py-2.5 text-xs font-semibold text-gray-900 focus:outline-none focus:ring-2 focus:ring-[#F5C518]"
                        />
                        <span className="text-xs font-semibold text-gray-600">%</span>
                        <span className="w-3.5 h-3.5 rounded-full border-2 border-[#F5C518] bg-amber-50 shrink-0" />
                      </div>
                    </div>

                    {/* Bütünleme Ağırlığı (Salt Okunur — Final Ağırlığına Eşit) */}
                    <div className="flex items-center justify-between gap-4">
                      <label className="text-xs font-bold text-gray-900 leading-snug">
                        Bütünleme
                        <br />
                        Ağırlığı
                      </label>
                      <div className="flex items-center gap-2">
                        <input
                          type="number"
                          readOnly
                          value={finalWeight}
                          className="w-20 rounded-2xl border border-gray-200 bg-gray-100/80 px-3.5 py-2.5 text-xs font-medium text-gray-500 cursor-not-allowed"
                        />
                        <span className="text-xs font-semibold text-gray-600">%</span>
                        <span className="w-3.5 h-3.5 rounded-full border border-amber-300 bg-amber-50/50 shrink-0" />
                      </div>
                    </div>
                  </div>

                  <div className="my-5 border-t border-gray-100" />

                  <div
                    className={`text-xs font-bold ${
                      isWeightValid ? 'text-emerald-600' : 'text-red-600'
                    }`}
                  >
                    Vize + Final Toplamı: {weightSum}% {isWeightValid ? '✓' : '(100% olmalıdır)'}
                  </div>

                  <p className="mt-2 text-xs text-gray-500 leading-relaxed">
                    Not: Bütünleme, final sınavının yerini alır ve aynı ağırlığa sahiptir.
                  </p>
                </div>
              </div>

              {/* Harf aralıkları, başarı eşikleri ve yürürlük */}
              <div className="grid grid-cols-1 md:grid-cols-2 gap-6 mt-6">
                <div className="bg-white rounded-2xl border border-gray-100 shadow-xs p-7">
                  <h3 className="text-base font-bold text-gray-900 mb-4">Harf Notu Aralıkları</h3>
                  <table className="w-full text-xs">
                    <thead>
                      <tr className="text-gray-500">
                        <th className="text-left py-1">Harf</th>
                        <th className="text-left py-1">En az</th>
                        <th className="text-left py-1">En çok</th>
                      </tr>
                    </thead>
                    <tbody>
                      {ranges.map((r, i) => (
                        <tr key={r.letter}>
                          <td className="py-1 font-semibold">{r.letter}</td>
                          {(['min', 'max'] as const).map((k) => (
                            <td key={k} className="py-1">
                              <input
                                type="number"
                                min={0}
                                max={100}
                                aria-label={`${r.letter} ${k === 'min' ? 'en az' : 'en çok'}`}
                                value={r[k]}
                                onChange={(e) =>
                                  setRanges(ranges.map((x, j) => (j === i ? { ...x, [k]: Number(e.target.value) } : x)))
                                }
                                className="w-16 rounded-lg border border-gray-200 px-2 py-1"
                              />
                            </td>
                          ))}
                        </tr>
                      ))}
                    </tbody>
                  </table>
                  <p className="mt-2 text-[11px] text-gray-500">Aralıklar 0–100’ü boşluksuz ve çakışmasız kapsamalıdır.</p>
                </div>
                <div className="bg-white rounded-2xl border border-gray-100 shadow-xs p-7 space-y-4">
                  <h3 className="text-base font-bold text-gray-900">Başarı Eşikleri ve Yürürlük</h3>
                  <label className="flex items-center justify-between gap-3 text-xs font-bold text-gray-900">
                    Sınav başarı eşiği (%)
                    <input type="number" min={1} max={100} value={passThreshold} onChange={(e) => setPassThreshold(Number(e.target.value))}
                      className="w-20 rounded-2xl border border-gray-200 bg-gray-50/70 px-3.5 py-2.5" />
                  </label>
                  <label className="flex items-center justify-between gap-3 text-xs font-bold text-gray-900">
                    Öğrenme çıktısı başarı eşiği (%)
                    <input type="number" min={1} max={100} value={outcomeThreshold} onChange={(e) => setOutcomeThreshold(Number(e.target.value))}
                      className="w-20 rounded-2xl border border-gray-200 bg-gray-50/70 px-3.5 py-2.5" />
                  </label>
                  <label className="block text-xs font-bold text-gray-900">
                    Yürürlük dönemi
                    <select value={effectiveTermId} onChange={(e) => setEffectiveTermId(e.target.value === '' ? '' : Number(e.target.value))}
                      className="mt-1.5 w-full rounded-2xl border border-gray-200 bg-gray-50/70 px-3.5 py-2.5 font-medium">
                      <option value="">Yalnızca bundan sonra açılacak dersler</option>
                      {openTerms.map((t) => (
                        <option key={t.id} value={t.id}>{t.academicYear} {t.season === 'Fall' ? 'Güz' : t.season === 'Spring' ? 'Bahar' : 'Yaz'} ve sonrası</option>
                      ))}
                    </select>
                  </label>
                  <p className="text-[11px] text-gray-500 leading-relaxed">
                    Yürürlük dönemi seçilirse o dönem ve sonrasındaki açık dönemlerin ders planlarına harf aralıkları ve eşikler uygulanır;
                    öğretim elemanının belirlediği bileşen ağırlıkları değişmez. Kapanmış ve arşivlenmiş dönemlerin sonuçları hiçbir zaman değişmez.
                  </p>
                  <p className="text-[11px] text-gray-600">Geçerli sürüm: <strong>v{gradingRule?.version ?? 1}</strong></p>
                </div>
              </div>

              {history.length > 0 && (
                <div className="mt-6 bg-white rounded-2xl border border-gray-100 shadow-xs p-7">
                  <h3 className="text-base font-bold text-gray-900 mb-3">Sürüm Geçmişi</h3>
                  <table className="w-full text-xs">
                    <thead>
                      <tr className="text-gray-500 text-left">
                        <th className="py-1">Sürüm</th><th>Tarih</th><th>Değiştiren</th><th>Vize/Final</th><th>Eşikler</th><th>Yürürlük</th><th>Uygulanan plan</th>
                      </tr>
                    </thead>
                    <tbody className="divide-y divide-gray-100">
                      {history.map((h) => (
                        <tr key={`${h.version}-${h.changedAt}`}>
                          <td className="py-1.5 font-semibold">v{h.version}</td>
                          <td>{new Date(h.changedAt).toLocaleString('tr-TR')}</td>
                          <td>{h.changedBy ?? '—'}</td>
                          <td>%{h.midtermWeight} / %{h.finalWeight}</td>
                          <td>sınav %{h.passThreshold} · çıktı %{h.outcomeSuccessThreshold}</td>
                          <td>{h.effectiveFromTermLabel ?? 'Yeni dersler'}</td>
                          <td>{h.appliedOfferingCount}</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              )}

              {/* Kaydet / Sıfırla Butonları */}
              <div className="mt-6 flex items-center justify-center gap-3">
                <button
                  type="button"
                  disabled={!isWeightValid || saveGradingMutation.isPending}
                  onClick={() => saveGradingMutation.mutate()}
                  className="px-6 py-3 rounded-xl bg-[#FFD600] hover:bg-[#E0B10F] disabled:opacity-50 text-xs font-semibold text-gray-900 transition cursor-pointer"
                >
                  {saveGradingMutation.isPending ? 'Kaydediliyor...' : 'Ayarları Kaydet'}
                </button>
                <button
                  type="button"
                  onClick={() => {
                    setMidtermWeight(40);
                    setFinalWeight(60);
                  }}
                  className="px-6 py-3 rounded-xl bg-white border border-gray-200 hover:bg-gray-50 text-xs font-semibold text-gray-700 transition cursor-pointer"
                >
                  Varsayılana Sıfırla
                </button>
              </div>
            </div>
  );
};
