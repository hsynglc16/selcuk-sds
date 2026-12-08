import React, { useState } from 'react';
import { useParams } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import { Award, Download, Info, Printer, TrendingUp, Users } from 'lucide-react';
import { AppLayout } from '../components/AppLayout';
import { offeringsApi, extractErrorMessage } from '../api/client';

export const TermEvaluationPage: React.FC = () => {
  const { offeringId } = useParams<{ offeringId: string }>();
  const numericOfferingId = Number(offeringId);
  const [downloading, setDownloading] = useState(false);

  const {
    data: evalData,
    isLoading,
    error,
  } = useQuery({
    queryKey: ['term-evaluation', numericOfferingId],
    queryFn: () => offeringsApi.getTermEvaluation(numericOfferingId),
    enabled: Number.isFinite(numericOfferingId) && numericOfferingId > 0,
  });

  const handleDownloadExcel = async () => {
    try {
      setDownloading(true);
      const blob = await offeringsApi.exportTermEvaluationExcel(numericOfferingId);
      const url = window.URL.createObjectURL(blob);
      const a = document.createElement('a');
      a.href = url;
      a.download = `${evalData?.courseCode || 'Ders'}_Donem_Degerlendirme.xlsx`;
      a.click();
      window.URL.revokeObjectURL(url);
    } finally {
      setDownloading(false);
    }
  };

  return (
    <AppLayout
      breadcrumbs={[
        { label: 'Sınav Değerlendirme Sistemi', to: '/dashboard' },
        {
          label: evalData?.courseName || 'Ders Detayı',
          to: `/offerings/${numericOfferingId}`,
        },
        { label: 'Dönem Değerlendirme' },
      ]}
    >
      {isLoading ? (
        <div className="bg-white rounded-2xl border border-gray-100 p-12 text-center text-sm text-gray-500">
          Dönem sonu harf notu değerlendirmesi hesaplanıyor...
        </div>
      ) : error || !evalData ? (
        <div className="bg-amber-50 border border-amber-200 rounded-2xl p-8 text-center text-sm text-amber-900">
          {extractErrorMessage(
            error,
            'Dönem Değerlendirme için derste en az 2 sınavın tamamlanmış olması gerekir.'
          )}
        </div>
      ) : (
        <div className="max-w-6xl mx-auto space-y-6">
          {/* Başlık */}
          <div className="bg-white rounded-2xl shadow-sm border border-gray-100 p-6 flex flex-col sm:flex-row sm:items-center justify-between gap-4">
            <div>
              <h1 className="text-xl font-bold text-gray-900">
                Dönem Sonu Başarı ve Harf Notu Değerlendirmesi
              </h1>
              <p className="text-xs text-gray-500 mt-1">
                {evalData.courseCode} — {evalData.courseName} ({evalData.academicYear}) • Vize %
                {evalData.midtermWeight} + Final/Bütünleme %{evalData.finalWeight}
              </p>
            </div>
            <div className="flex items-center gap-2.5">
              <button
                type="button"
                onClick={() => window.print()}
                className="px-4 py-2 rounded-xl border border-gray-200 hover:bg-gray-50 text-xs font-semibold text-gray-700 flex items-center gap-1.5"
              >
                <Printer className="w-4 h-4" />
                Yazdır
              </button>
              <button
                type="button"
                disabled={downloading}
                onClick={handleDownloadExcel}
                className="px-4 py-2 rounded-xl bg-[#F5C518] hover:bg-[#E0B10F] text-xs font-semibold text-gray-900 flex items-center gap-1.5"
              >
                <Download className="w-4 h-4" />
                {downloading ? 'İndiriliyor...' : 'Excel İndir'}
              </button>
            </div>
          </div>

          {/* Özet Kartlar */}
          <div className="grid grid-cols-1 sm:grid-cols-3 gap-4">
            <div className="bg-white rounded-2xl shadow-sm border border-gray-100 p-5">
              <div className="flex items-center justify-between text-xs font-bold text-gray-400 uppercase">
                <span>TOPLAM ÖĞRENCİ</span>
                <Users className="w-4 h-4 text-[#F5C518]" />
              </div>
              <p className="text-2xl font-extrabold text-gray-900 mt-2">{evalData.totalStudents}</p>
            </div>
            <div className="bg-white rounded-2xl shadow-sm border border-gray-100 p-5">
              <div className="flex items-center justify-between text-xs font-bold text-gray-400 uppercase">
                <span>SINIF ORTALAMASI</span>
                <TrendingUp className="w-4 h-4 text-blue-500" />
              </div>
              <p className="text-2xl font-extrabold text-gray-900 mt-2">
                {evalData.classAverage.toFixed(2)}
              </p>
            </div>
            <div className="bg-white rounded-2xl shadow-sm border border-gray-100 p-5">
              <div className="flex items-center justify-between text-xs font-bold text-gray-400 uppercase">
                <span>GEÇME ORANI</span>
                <Award className="w-4 h-4 text-emerald-500" />
              </div>
              <p className="text-2xl font-extrabold text-gray-900 mt-2">
                %{evalData.passRate.toFixed(1)}
              </p>
            </div>
          </div>

          {/* Bütünleme Kuralı Bilgisi */}
          <div className="bg-blue-50 border border-blue-200 rounded-xl p-4 flex items-center gap-3 text-xs text-blue-900">
            <Info className="w-4 h-4 text-blue-600 shrink-0" />
            <span>
              <strong>Bütünleme Kuralı:</strong> Bütünleme sınavı final sınavının yerine geçer ve
              öğrencinin lehine olacak şekilde <code>EsasFinal = Max(Final, Bütünleme)</code>{' '}
              formülüyle dönem sonu başarı puanı hesaplanır.
            </span>
          </div>

          {/* Harf Notu Dağılımı */}
          <div className="bg-white rounded-2xl shadow-sm border border-gray-100 p-6 space-y-3">
            <h2 className="text-sm font-bold text-gray-900">Harf Notu Dağılımı</h2>
            <div className="grid grid-cols-2 sm:grid-cols-4 md:grid-cols-7 gap-3">
              {evalData.letterGradeDistribution.map((g) => (
                <div
                  key={g.letter}
                  className="border border-gray-100 rounded-xl p-3 text-center bg-gray-50/50"
                >
                  <span className="text-sm font-extrabold text-gray-900">{g.letter}</span>
                  <span className="block text-[11px] text-gray-400">
                    ({g.min}-{g.max})
                  </span>
                  <p className="text-lg font-bold text-[#E0B10F] mt-1">{g.count}</p>
                  <span className="text-[11px] text-gray-500">%{g.percentage.toFixed(1)}</span>
                </div>
              ))}
            </div>
          </div>

          {/* Öğrenci Harf Notu Tablosu */}
          <div className="bg-white rounded-2xl shadow-sm border border-gray-100 p-6 space-y-4">
            <h2 className="text-sm font-bold text-gray-900">Öğrenci Dönem Sonu Not Listesi</h2>
            <div className="overflow-x-auto">
              <table className="w-full text-left text-xs">
                <thead className="bg-gray-50 text-gray-600 uppercase">
                  <tr>
                    <th className="px-4 py-3">Öğrenci No</th>
                    <th className="px-4 py-3">Ad Soyad</th>
                    <th className="px-4 py-3">Vize (%{evalData.midtermWeight})</th>
                    <th className="px-4 py-3">Final (%{evalData.finalWeight})</th>
                    <th className="px-4 py-3">Bütünleme (%{evalData.makeupWeight})</th>
                    <th className="px-4 py-3">Esas Final</th>
                    <th className="px-4 py-3">Dönem Sonu Puanı</th>
                    <th className="px-4 py-3">Harf Notu</th>
                    <th className="px-4 py-3">Durum</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-gray-100">
                  {evalData.students.map((st) => (
                    <tr key={st.studentNumber} className="hover:bg-gray-50/60">
                      <td className="px-4 py-3 font-mono font-semibold text-gray-900">
                        {st.studentNumber}
                      </td>
                      <td className="px-4 py-3 font-medium text-gray-800">{st.fullName}</td>
                      <td className="px-4 py-3">
                        {st.midtermScore === -1 ? (
                          <span className="px-2 py-0.5 rounded-full text-[10px] font-semibold bg-gray-100 text-gray-600">
                            -1 (Girmedi)
                          </span>
                        ) : (
                          st.midtermScore ?? '-'
                        )}
                      </td>
                      <td className="px-4 py-3">
                        {st.finalScore === -1 ? (
                          <span className="px-2 py-0.5 rounded-full text-[10px] font-semibold bg-gray-100 text-gray-600">
                            -1 (Girmedi)
                          </span>
                        ) : (
                          st.finalScore ?? '-'
                        )}
                      </td>
                      <td className="px-4 py-3">
                        {st.makeupScore === -1 ? (
                          <span className="px-2 py-0.5 rounded-full text-[10px] font-semibold bg-gray-100 text-gray-600">
                            -1 (Girmedi)
                          </span>
                        ) : (
                          st.makeupScore ?? '-'
                        )}
                      </td>
                      <td className="px-4 py-3 font-semibold text-gray-900">
                        {st.effectiveFinalScore}{' '}
                        {st.usedMakeup && (
                          <span className="text-[10px] text-amber-700 bg-amber-50 px-1.5 py-0.5 rounded">
                            Büt
                          </span>
                        )}
                      </td>
                      <td className="px-4 py-3 font-bold text-gray-900">
                        {st.termScore.toFixed(2)}
                      </td>
                      <td className="px-4 py-3 font-extrabold text-gray-900">{st.letterGrade}</td>
                      <td className="px-4 py-3">
                        <span
                          className={`px-2.5 py-1 rounded-full text-[11px] font-semibold ${
                            st.status === 'Kaldı'
                              ? 'bg-red-50 text-red-700'
                              : st.status === 'Şartlı Geçti'
                              ? 'bg-amber-50 text-amber-700'
                              : 'bg-emerald-50 text-emerald-700'
                          }`}
                        >
                          {st.status}
                        </span>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </div>
        </div>
      )}
    </AppLayout>
  );
};
