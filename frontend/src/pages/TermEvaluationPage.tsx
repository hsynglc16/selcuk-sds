import React, { useState } from 'react';
import { HelpTip } from '../components/HelpTip';
import { Link, useParams } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import { AlertTriangle, Award, Download, FileText, History, Printer, TrendingUp, Users } from 'lucide-react';
import { AppLayout } from '../components/AppLayout';
import { offeringsApi, extractErrorMessage } from '../api/client';
import { assessmentApi, COMPONENT_TYPE_LABELS, type TermComponentColumnDto } from '../api/assessment';
import { AssessmentPlanEditor } from '../components/assessment/AssessmentPlanEditor';
import { DirectScoresPanel } from '../components/assessment/DirectScoresPanel';
import { useAuth } from '../context/AuthContext';
import { getOfferingCapabilities } from '../lib/access';
import { saveBlob } from '../lib/download';
import { SignatureBlock } from '../components/report/SignatureBlock';
import { signersFromStaff } from '../lib/reportSigners';

const WRITABLE = ['Draft', 'Active'];

export const TermEvaluationPage: React.FC = () => {
  const { offeringId } = useParams<{ offeringId: string }>();
  const id = Number(offeringId);
  const enabled = Number.isFinite(id) && id > 0;
  const { profile } = useAuth();
  const [downloading, setDownloading] = useState(false);
  const [scoreComponentId, setScoreComponentId] = useState<number | null>(null);

  const { data: offering } = useQuery({
    queryKey: ['offering', id],
    queryFn: () => offeringsApi.get(id),
    enabled,
  });
  const { data: plan } = useQuery({
    queryKey: ['assessment-plan', id],
    queryFn: () => assessmentApi.getPlan(id),
    enabled,
  });
  const { data: evalData, isLoading, error } = useQuery({
    queryKey: ['plan-term-evaluation', id],
    queryFn: () => assessmentApi.evaluate(id),
    enabled,
  });

  const caps = getOfferingCapabilities(profile, offering);
  const termWritable = !!offering && WRITABLE.includes(offering.termStatus);
  const headOrFaculty =
    !!offering &&
    (!!profile?.isFacultyManagement || !!profile?.headOfDepartments.some((d) => d.id === offering.departmentId));
  const canEditPlan = termWritable && (headOrFaculty || caps.staffRole === 'Responsible');
  const responsibles = (offering?.staff ?? [])
    .filter((m) => m.role === 'Responsible')
    .map((m) => m.fullName)
    .join(', ');
  const directComponents = (plan?.components ?? []).filter((c) => !c.isExamBacked);
  const selectedDirect = directComponents.find((c) => c.id === scoreComponentId) ?? null;

  const handleDownloadExcel = async () => {
    try {
      setDownloading(true);
      const blob = await assessmentApi.exportExcel(id);
      saveBlob(blob, `${evalData?.courseCode || 'Ders'}_Donem_Degerlendirme.xlsx`);
    } finally {
      setDownloading(false);
    }
  };

  const groupHeads = (evalData?.components ?? []).filter((c) =>
    (evalData?.components ?? []).some((x) => x.parentComponentId === c.id),
  );
  const hasBonus = (evalData?.components ?? []).some((c) => c.type === 'Bonus');

  const scoreCell = (value: number | null | undefined, absent: boolean, replaced: boolean) => {
    if (value === null || value === undefined || value < 0 || absent) {
      return <span className="text-gray-400">Girmedi</span>;
    }
    return <span className={replaced ? 'line-through text-gray-400' : ''}>{value}</span>;
  };

  return (
    <AppLayout
      breadcrumbs={[
        { label: 'Sınav Değerlendirme Sistemi', to: '/dashboard' },
        { label: offering?.courseName || 'Ders Detayı', to: `/offerings/${id}` },
        { label: 'Değerlendirme Planı ve Dönem Sonu' },
      ]}
    >
      <div className="max-w-6xl mx-auto space-y-6">
        <div className="bg-white rounded-2xl shadow-sm border border-gray-100 p-6">
          <AssessmentPlanEditor offeringId={id} canEdit={canEditPlan} />
        </div>

        {directComponents.length > 0 && (
          <div className="bg-white rounded-2xl shadow-sm border border-gray-100 p-6 space-y-4 print:hidden">
            <div className="flex flex-wrap items-center gap-2">
              <span className="text-sm font-bold text-gray-900 mr-2">Sınav dışı bileşen notları:</span>
              {directComponents.map((c) => (
                <button
                  key={c.id}
                  type="button"
                  aria-pressed={scoreComponentId === c.id}
                  onClick={() => setScoreComponentId(scoreComponentId === c.id ? null : c.id)}
                  className={`px-3 py-1.5 rounded-xl text-xs font-semibold border ${
                    scoreComponentId === c.id ? 'bg-amber-50 border-amber-300' : 'border-gray-200 hover:bg-gray-50'
                  }`}
                >
                  {c.name} <span className="text-gray-500">({COMPONENT_TYPE_LABELS[c.type]})</span>
                  {c.hasScores ? ' ✓' : ''}
                </button>
              ))}
            </div>
            {selectedDirect && (
              <DirectScoresPanel
                key={selectedDirect.id}
                offeringId={id}
                componentId={selectedDirect.id}
                componentName={selectedDirect.name}
                canEdit={caps.canEditExams}
                maxScore={selectedDirect.type === 'Bonus' ? (plan?.bonusMaxPoints ?? 5) : 100}
              />
            )}
          </div>
        )}

        {isLoading ? (
          <div className="bg-white rounded-2xl border border-gray-100 p-12 text-center text-sm text-gray-500">
            Dönem sonu değerlendirmesi hesaplanıyor...
          </div>
        ) : error || !evalData ? (
          <div className="bg-amber-50 border border-amber-200 rounded-2xl p-8 text-center text-sm text-amber-900">
            {extractErrorMessage(error, 'Dönem değerlendirmesi hesaplanamadı.')}
          </div>
        ) : (
          <>
            <div className="bg-white rounded-2xl shadow-sm border border-gray-100 p-6 flex flex-col sm:flex-row sm:items-center justify-between gap-4">
              <div>
                <h1 className="text-xl font-bold text-gray-900 flex items-center gap-2">
                  Dönem Sonu Başarı ve Harf Notu Değerlendirmesi
                  <HelpTip text="Önce Değerlendirme Planı’nda bileşenleri ve ağırlıkları (grup içi ve dönem toplamları 100) kaydedin; harf notları bu plana ve Dekanlığın not politikasına göre hesaplanır. Raporu hazırlayıp Bölüm Başkanlığına gönderebilirsiniz." />
                </h1>
                <p className="text-xs text-gray-500 mt-1">
                  {evalData.courseCode} — {evalData.courseName} • {evalData.academicYear} {evalData.season}
                  {responsibles ? ` • ${responsibles}` : ''} • Rapor tarihi{' '}
                  {new Date().toLocaleDateString('tr-TR')}
                </p>
                <p className="text-xs text-gray-600 mt-1">{planDescription(evalData.components, evalData.bonusMaxPoints ?? 0).join(' • ')}</p>
              </div>
              <div className="flex items-center gap-2.5 print:hidden">
                <Link
                  to={`/reports/term/${offeringId}`}
                  className="px-4 py-2 rounded-xl border border-gray-200 hover:bg-gray-50 text-xs font-semibold text-gray-700 flex items-center gap-1.5"
                >
                  <FileText className="w-4 h-4" aria-hidden="true" /> Rapor (PDF / Word)
                </Link>
                <button
                  type="button"
                  onClick={() => window.print()}
                  className="px-4 py-2 rounded-xl border border-gray-200 hover:bg-gray-50 text-xs font-semibold text-gray-700 flex items-center gap-1.5"
                >
                  <Printer className="w-4 h-4" aria-hidden="true" /> Yazdır / PDF
                </button>
                <button
                  type="button"
                  onClick={handleDownloadExcel}
                  disabled={downloading}
                  className="px-4 py-2 rounded-xl bg-[#F5C518] hover:bg-[#E0B10F] text-gray-900 text-xs font-bold flex items-center gap-1.5 disabled:opacity-50"
                >
                  <Download className="w-4 h-4" aria-hidden="true" /> {downloading ? 'İndiriliyor…' : 'Excel İndir'}
                </button>
              </div>
            </div>

            {evalData.missingComponents.length > 0 && (
              <div role="status" className="bg-amber-50 border border-amber-200 rounded-2xl p-4 text-xs text-amber-900 flex gap-2">
                <AlertTriangle className="w-4 h-4 shrink-0" aria-hidden="true" />
                <span>
                  Henüz tamamlanmamış bileşenler: <strong>{evalData.missingComponents.join(', ')}</strong>. Bu bileşenler
                  0 olarak hesaplanmıştır; sonuçlar geçicidir.
                </span>
              </div>
            )}

            <div className="grid grid-cols-1 sm:grid-cols-3 gap-4">
              <div className="bg-white rounded-2xl shadow-sm border border-gray-100 p-5">
                <div className="flex items-center gap-2 text-xs text-gray-500">
                  <Users className="w-4 h-4" aria-hidden="true" /> Öğrenci sayısı
                </div>
                <div className="text-2xl font-extrabold mt-1">{evalData.totalStudents}</div>
              </div>
              <div className="bg-white rounded-2xl shadow-sm border border-gray-100 p-5">
                <div className="flex items-center gap-2 text-xs text-gray-500">
                  <TrendingUp className="w-4 h-4" aria-hidden="true" /> Sınıf ortalaması
                </div>
                <div className="text-2xl font-extrabold mt-1">{evalData.classAverage}</div>
              </div>
              <div className="bg-white rounded-2xl shadow-sm border border-gray-100 p-5">
                <div className="flex items-center gap-2 text-xs text-gray-500">
                  <Award className="w-4 h-4" aria-hidden="true" /> Geçme oranı
                </div>
                <div className="text-2xl font-extrabold mt-1">%{evalData.passRate}</div>
              </div>
            </div>

            <div className="bg-white rounded-2xl shadow-sm border border-gray-100 p-6 space-y-3">
              <h2 className="text-sm font-bold text-gray-900">Harf Notu Dağılımı</h2>
              <div className="grid grid-cols-4 sm:grid-cols-7 gap-2">
                {evalData.letterGradeDistribution.map((d) => (
                  <div key={d.letter} className="rounded-xl border border-gray-100 p-3 text-center">
                    <div className="text-sm font-bold">{d.letter}</div>
                    <div className="text-lg font-extrabold">{d.count}</div>
                    <div className="text-[10px] text-gray-500">
                      %{d.percentage} • {d.min}–{d.max}
                    </div>
                  </div>
                ))}
              </div>
            </div>

            {evalData.previousTerms.length > 0 && (
              <div className="bg-white rounded-2xl shadow-sm border border-gray-100 p-6 space-y-3">
                <h2 className="text-sm font-bold text-gray-900 flex items-center gap-2">
                  <History className="w-4 h-4" aria-hidden="true" /> Önceki dönemlerle karşılaştırma
                </h2>
                <table className="w-full text-left text-xs">
                  <thead className="bg-gray-50 text-gray-600">
                    <tr>
                      <th className="px-3 py-2">Dönem</th>
                      <th className="px-3 py-2">Öğrenci</th>
                      <th className="px-3 py-2">Ortalama</th>
                      <th className="px-3 py-2">Geçme oranı</th>
                      <th className="px-3 py-2">Çıktı sürümü</th>
                    </tr>
                  </thead>
                  <tbody>
                    <tr className="border-t border-gray-100 font-semibold bg-amber-50/40">
                      <td className="px-3 py-2">
                        {evalData.academicYear} {evalData.season} (bu dönem)
                      </td>
                      <td className="px-3 py-2">{evalData.totalStudents}</td>
                      <td className="px-3 py-2">{evalData.classAverage}</td>
                      <td className="px-3 py-2">%{evalData.passRate}</td>
                      <td className="px-3 py-2">{evalData.outcomeSetVersionNo ? `v${evalData.outcomeSetVersionNo}` : '—'}</td>
                    </tr>
                    {evalData.previousTerms.map((p) => (
                      <tr key={p.offeringId} className="border-t border-gray-100">
                        <td className="px-3 py-2">
                          {p.academicYear} {p.season}
                        </td>
                        <td className="px-3 py-2">{p.studentCount}</td>
                        <td className="px-3 py-2">{p.classAverage}</td>
                        <td className="px-3 py-2">%{p.passRate}</td>
                        <td className="px-3 py-2">
                          {p.outcomeSetVersionNo ? `v${p.outcomeSetVersionNo}` : '—'}
                          {p.outcomeSetDiffers && (
                            <span className="ml-2 px-1.5 py-0.5 rounded bg-amber-100 text-amber-800 text-[10px] font-semibold">
                              Çıktı tanımları farklı
                            </span>
                          )}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}

            <div className="bg-white rounded-2xl shadow-sm border border-gray-100 p-6 space-y-4">
              <h2 className="text-sm font-bold text-gray-900">Öğrenci Bazlı Dönem Sonu Notları</h2>
              <div className="overflow-x-auto">
                <table className="w-full text-left text-xs">
                  <thead className="bg-gray-50 text-gray-600">
                    <tr>
                      <th className="px-3 py-2">Öğrenci No</th>
                      <th className="px-3 py-2">Ad Soyad</th>
                      {evalData.components.map((c) => (
                        <th key={c.id} className="px-3 py-2 whitespace-nowrap">
                          {c.name} {columnSuffix(c, evalData.bonusMaxPoints ?? 0)}
                        </th>
                      ))}
                      {groupHeads.map((h) => (
                        <th key={`g-${h.id}`} className="px-3 py-2 whitespace-nowrap bg-amber-50">
                          {h.name} grubu (%{h.weight})
                        </th>
                      ))}
                      {hasBonus && <th className="px-3 py-2 whitespace-nowrap">Eklenen bonus</th>}
                      <th className="px-3 py-2">Dönem Puanı</th>
                      <th className="px-3 py-2">Harf</th>
                      <th className="px-3 py-2">Durum</th>
                    </tr>
                  </thead>
                  <tbody>
                    {evalData.students.map((s) => (
                      <tr key={s.studentNumber} className="border-t border-gray-100">
                        <td className="px-3 py-2 font-mono">{s.studentNumber}</td>
                        <td className="px-3 py-2">{s.fullName}</td>
                        {evalData.components.map((c) => (
                          <td key={c.id} className="px-3 py-2">
                            {c.replacesComponentId !== null && s.componentScores[c.id] == null
                              ? <span className="text-gray-300">—</span>
                              : scoreCell(
                                  s.componentScores[c.id],
                                  s.absentComponentIds.includes(c.id),
                                  s.replacedComponentIds.includes(c.id),
                                )}
                          </td>
                        ))}
                        {groupHeads.map((h) => (
                          <td key={`g-${h.id}`} className="px-3 py-2 bg-amber-50 font-semibold">
                            {s.groupScores?.[h.id] ?? '—'}
                          </td>
                        ))}
                        {hasBonus && <td className="px-3 py-2">{s.bonusApplied ? `+${s.bonusApplied}` : '—'}</td>}
                        <td className="px-3 py-2 font-bold">{s.termScore}</td>
                        <td className="px-3 py-2 font-bold">{s.letterGrade}</td>
                        <td
                          className={`px-3 py-2 font-semibold ${
                            s.status === 'Kaldı' ? 'text-red-600' : s.status === 'Şartlı Geçer' ? 'text-amber-600' : 'text-emerald-600'
                          }`}
                        >
                          {s.status}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              <p className="text-[11px] text-gray-500">
                Üstü çizili not, yerine geçen bileşen (bütünleme) daha yüksek olduğu için hesaba katılmamıştır. Grup sütunları,
                sınav ve gruba bağlı bileşenlerin grup içi ağırlıklarla birleşmiş puanıdır; dönem puanına grubun ağırlığıyla yansır.
                Bonus ayrıca eklenir ve dönem puanı 100'ü geçemez.
              </p>
            </div>
            <SignatureBlock signers={signersFromStaff(offering?.staff)} className="hidden print:block" />
          </>
        )}
      </div>
    </AppLayout>
  );
};

function columnSuffix(c: TermComponentColumnDto, bonusMax: number): string {
  if (c.replacesComponentId !== null) return '(yerine geçer)';
  if (c.type === 'Bonus') return `(ek puan, en fazla ${bonusMax})`;
  if (c.parentComponentId != null) return `(grup içi %${c.groupWeight ?? 0})`;
  if ((c.groupWeight ?? 0) > 0) return `(grup içi %${c.groupWeight})`;
  return `(%${c.weight})`;
}

function planDescription(components: TermComponentColumnDto[], bonusMax: number): string[] {
  const lines: string[] = [];
  for (const head of components) {
    if (head.replacesComponentId !== null || head.parentComponentId != null || head.type === 'Bonus') continue;
    const members = components.filter((c) => c.parentComponentId === head.id);
    const replacer = components.find((c) => c.replacesComponentId === head.id);
    const headText = replacer ? `${head.name} (lehine ise ${replacer.name})` : head.name;
    if (members.length === 0) lines.push(`${headText} %${head.weight}`);
    else
      lines.push(
        `${head.name} grubu %${head.weight} = ${[`${headText} %${head.groupWeight ?? 0}`, ...members.map((m) => `${m.name} %${m.groupWeight ?? 0}`)].join(' + ')}`,
      );
  }
  const bonus = components.find((c) => c.type === 'Bonus');
  if (bonus) lines.push(`${bonus.name}: ayrıca eklenir, en fazla ${bonusMax} puan`);
  return lines;
}
