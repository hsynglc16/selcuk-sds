import React, { useState } from 'react';
import { Link } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import { FileText } from 'lucide-react';
import { secondaryButtonClass } from '../PanelShell';
import { departmentsApi, termsApi } from '../../api/client';
import { pickDefaultTerm } from '../../lib/access';

const selectClass =
  'rounded-xl border border-gray-200 bg-white px-3.5 py-2 text-xs font-medium focus:outline-none focus:ring-2 focus:ring-[#F5C518]';

/**
 * Dekanlık Paneli: bölüm raporuna (PDF / Word / Excel) bölüm ve dönem seçerek ulaşır. Bu bağlantı önceden yalnızca
 * Bölüm Paneli'ndeydi; Dekanlık Bölüm Paneli'ne erişemediği için buraya taşındı.
 */
export const DepartmentReportPicker: React.FC = () => {
  const { data: departments = [] } = useQuery({ queryKey: ['departments'], queryFn: () => departmentsApi.list() });
  const { data: terms = [] } = useQuery({ queryKey: ['terms'], queryFn: () => termsApi.list() });
  const [departmentId, setDepartmentId] = useState<number | ''>('');
  const [termId, setTermId] = useState<number | ''>('');
  const selectedTerm = termId === '' ? pickDefaultTerm(terms)?.id : termId;

  if (departments.length === 0 || terms.length === 0) return null;

  return (
    <div className="mb-5 flex flex-wrap items-center gap-3">
      <label htmlFor="faculty-report-dept" className="text-xs font-semibold text-gray-700">
        Bölüm raporu:
      </label>
      <select
        id="faculty-report-dept"
        value={departmentId}
        onChange={(e) => setDepartmentId(e.target.value === '' ? '' : Number(e.target.value))}
        className={selectClass}
      >
        <option value="">Bölüm seçin</option>
        {departments.map((d) => (
          <option key={d.id} value={d.id}>
            {d.name}
          </option>
        ))}
      </select>
      <label htmlFor="faculty-report-term" className="sr-only">
        Bölüm raporu dönemi
      </label>
      <select
        id="faculty-report-term"
        value={selectedTerm ?? ''}
        onChange={(e) => setTermId(Number(e.target.value))}
        className={selectClass}
      >
        {terms.map((t) => (
          <option key={t.id} value={t.id}>
            {t.label}
          </option>
        ))}
      </select>
      {departmentId !== '' && selectedTerm && (
        <Link to={`/reports/department/${departmentId}?termId=${selectedTerm}`} className={secondaryButtonClass}>
          <FileText className="w-3.5 h-3.5" aria-hidden="true" />
          Bölüm raporu (PDF / Word / Excel)
        </Link>
      )}
    </div>
  );
};
