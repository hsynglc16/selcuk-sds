import React, { useEffect, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { adminApi, extractErrorMessage } from '../api/client';

/** Faculty grading policy: exam weights (Dekanlık only; moved from the former admin page). */
export const GradingRulesPanel: React.FC = () => {
  const queryClient = useQueryClient();

  const { data: gradingRule } = useQuery({
    queryKey: ['grading-rules'],
    queryFn: () => adminApi.getGradingRules(),
  });

  const [midtermWeight, setMidtermWeight] = useState<number>(40);
  const [finalWeight, setFinalWeight] = useState<number>(60);
  const [gradingSavedMsg, setGradingSavedMsg] = useState<string | null>(null);
  const [gradingError, setGradingError] = useState<string | null>(null);

  useEffect(() => {
    if (gradingRule) {
      setMidtermWeight(gradingRule.midtermWeight);
      setFinalWeight(gradingRule.finalWeight);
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
      }),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['grading-rules'] });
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
