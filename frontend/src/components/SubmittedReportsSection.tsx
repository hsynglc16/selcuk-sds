import React from 'react';
import { Link } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import { extractErrorMessage } from '../api/client';
import { courseReportsApi, REPORT_STATUS_LABELS } from '../api/courseReports';

/**
 * Bölüm başkanlığı / dekanlık: öğretim elemanlarının "Bölüm Başkanlığına Gönder" ile ilettiği raporlar (madde 11).
 * Taslak raporlar burada görünmez.
 */
export const SubmittedReportsSection: React.FC<{ departmentName?: string | null }> = ({ departmentName }) => {
  const { data = [], isLoading, error } = useQuery({
    queryKey: ['report-submissions'],
    queryFn: () => courseReportsApi.listSubmitted(),
  });
  const rows = departmentName ? data.filter((r) => r.departmentName === departmentName) : data;

  if (isLoading) return <p className="text-xs text-gray-500">Gönderilen raporlar yükleniyor…</p>;
  if (error) return <p role="alert" className="text-xs text-red-600">{extractErrorMessage(error, 'Raporlar yüklenemedi.')}</p>;

  return (
    <div className="bg-white rounded-2xl shadow-sm border border-gray-100 p-6 space-y-3">
      <div>
        <h2 className="text-sm font-bold text-gray-900">Gönderilen Raporlar</h2>
        <p className="text-[11px] text-gray-500">
          Yalnızca öğretim elemanının inceleyip Bölüm Başkanlığına gönderdiği raporlar listelenir. Raporu açıp inceleyebilir,
          gerekirse gerekçesiyle revizyon isteyebilirsiniz.
        </p>
      </div>
      {rows.length === 0 ? (
        <p className="text-xs text-gray-500">Henüz gönderilmiş rapor yok.</p>
      ) : (
        <div className="overflow-x-auto">
          <table className="w-full text-left text-xs">
            <thead className="bg-gray-50 text-gray-600">
              <tr>
                <th className="px-3 py-2">Ders</th>
                <th className="px-3 py-2">Rapor</th>
                <th className="px-3 py-2">Dönem</th>
                <th className="px-3 py-2">Öğretim elemanı</th>
                <th className="px-3 py-2">Durum</th>
                <th className="px-3 py-2">Gönderim</th>
                <th className="px-3 py-2"><span className="sr-only">Aç</span></th>
              </tr>
            </thead>
            <tbody>
              {rows.map((r) => (
                <tr key={r.id} className="border-t border-gray-100">
                  <td className="px-3 py-2 font-semibold">
                    {r.courseCode} {r.courseName}
                  </td>
                  <td className="px-3 py-2">{r.title}</td>
                  <td className="px-3 py-2">
                    {r.academicYear} {r.season}
                  </td>
                  <td className="px-3 py-2">{r.instructors}</td>
                  <td className="px-3 py-2">
                    {REPORT_STATUS_LABELS[r.status]}
                    {r.status === 'RevisionRequested' && r.reviewNote ? (
                      <span className="block text-[11px] text-amber-700">{r.reviewNote}</span>
                    ) : null}
                  </td>
                  <td className="px-3 py-2">{r.submittedAt ? new Date(r.submittedAt).toLocaleString('tr-TR') : '—'}</td>
                  <td className="px-3 py-2">
                    {r.status === 'Submitted' && (
                      <Link
                        to={r.examId ? `/reports/exam/${r.examId}` : `/reports/term/${r.offeringId}`}
                        className="text-indigo-600 font-semibold hover:underline"
                      >
                        Raporu aç
                      </Link>
                    )}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </div>
  );
};
