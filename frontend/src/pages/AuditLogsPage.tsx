import React, { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { AppLayout } from '../components/AppLayout';
import { SystemLogsSection } from '../components/SystemLogsSection';
import { Alert, Card, SectionHeader, inputClass, secondaryButtonClass, tdClass, thClass } from '../components/PanelShell';
import { auditLogsApi, departmentsApi, extractErrorMessage } from '../api/client';
import { useAuth } from '../context/AuthContext';
import type { AuditLogDto } from '../types';

export const AUDIT_ACTION_LABELS: Record<string, string> = {
  UserCreated: 'Kullanıcı açıldı',
  UserUpdated: 'Kullanıcı güncellendi',
  UserDeactivated: 'Kullanıcı pasifleştirildi',
  UserActivated: 'Kullanıcı aktifleştirildi',
  PasswordResetIssued: 'Geçici şifre verildi',
  PasswordResetRejected: 'Şifre talebi reddedildi',
  OrgRoleAssigned: 'Kurumsal rol verildi',
  OrgRoleRevoked: 'Kurumsal rol kaldırıldı',
  StaffAssigned: 'Ders ataması yapıldı',
  StaffRevoked: 'Ders ataması kaldırıldı',
  TermCreated: 'Dönem oluşturuldu',
  TermStatusChanged: 'Dönem durumu değişti',
  DepartmentCreated: 'Bölüm oluşturuldu',
  DepartmentUpdated: 'Bölüm güncellendi',
  CatalogCourseCreated: 'Katalog dersi eklendi',
  CatalogCourseUpdated: 'Katalog dersi güncellendi',
  OfferingCreated: 'Ders açıldı',
  OfferingDeleted: 'Ders açılışı silindi',
  ScoreCorrectedInClosedTerm: 'Kapalı dönemde not düzeltmesi',
  ScoreChanged: 'Not değişikliği',
  ScoreChangeReverted: 'Not değişikliği geri alındı',
  BolognaImportApplied: 'Bologna aktarımı uygulandı',
  OutcomeSetCreated: 'Öğrenme çıktısı sürümü oluşturuldu',
  OfferingOutcomeSetUpgraded: 'Açılış yeni çıktı sürümüne geçti',
  CatalogCourseDeactivated: 'Katalog dersi pasifleştirildi',
};

const PAGE_SIZE = 25;

function formatJson(json?: string | null): string {
  if (!json) return '';
  try {
    return JSON.stringify(JSON.parse(json), null, 1);
  } catch {
    return json;
  }
}

export const AuditLogsPage: React.FC = () => {
  const { profile, isFacultyManagement } = useAuth();
  const [page, setPage] = useState(1);
  const [departmentId, setDepartmentId] = useState<number | ''>('');
  const [action, setAction] = useState('');
  const [from, setFrom] = useState('');
  const [to, setTo] = useState('');
  const [expanded, setExpanded] = useState<number | null>(null);

  const { data: allDepartments = [] } = useQuery({
    queryKey: ['departments'],
    queryFn: () => departmentsApi.list(),
    enabled: isFacultyManagement,
  });
  const departments = isFacultyManagement ? allDepartments : profile?.headOfDepartments ?? [];
  const departmentNames = new Map(departments.map((d) => [d.id, d.name]));

  const params = {
    departmentId: departmentId === '' ? undefined : departmentId,
    action: action || undefined,
    from: from ? new Date(`${from}T00:00:00`).toISOString() : undefined,
    to: to ? new Date(`${to}T23:59:59`).toISOString() : undefined,
    page,
    pageSize: PAGE_SIZE,
  };

  const { data, isLoading, error } = useQuery({
    queryKey: ['audit-logs', params],
    queryFn: () => auditLogsApi.list(params),
    placeholderData: (prev) => prev,
  });

  const totalPages = data ? Math.max(1, Math.ceil(data.totalCount / data.pageSize)) : 1;
  const resetPage = () => setPage(1);

  return (
    <AppLayout
      breadcrumbs={[{ label: 'Sınav Değerlendirme Sistemi', to: '/dashboard' }, { label: 'Denetim Kayıtları' }]}
    >
      <SectionHeader
        title="Denetim Kayıtları"
        description={
          isFacultyManagement
            ? 'Fakültedeki kritik işlemlerin değiştirilemez kaydı.'
            : 'Bölümünüzdeki kritik işlemlerin değiştirilemez kaydı.'
        }
      />
      <Alert kind="error" message={error ? extractErrorMessage(error, 'Kayıtlar alınamadı.') : null} />

      <Card className="p-4 mb-4">
        <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-3">
          <select
            aria-label="Bölüm"
            value={departmentId}
            onChange={(e) => {
              setDepartmentId(e.target.value === '' ? '' : Number(e.target.value));
              resetPage();
            }}
            className={inputClass}
          >
            <option value="">{isFacultyManagement ? 'Tüm kayıtlar' : 'Tüm bölümlerim'}</option>
            {departments.map((d) => (
              <option key={d.id} value={d.id}>
                {d.name}
              </option>
            ))}
          </select>
          <select
            aria-label="İşlem"
            value={action}
            onChange={(e) => {
              setAction(e.target.value);
              resetPage();
            }}
            className={inputClass}
          >
            <option value="">Tüm işlemler</option>
            {Object.entries(AUDIT_ACTION_LABELS).map(([key, label]) => (
              <option key={key} value={key}>
                {label}
              </option>
            ))}
          </select>
          <input
            type="date"
            aria-label="Başlangıç tarihi"
            value={from}
            onChange={(e) => {
              setFrom(e.target.value);
              resetPage();
            }}
            className={inputClass}
          />
          <input
            type="date"
            aria-label="Bitiş tarihi"
            value={to}
            onChange={(e) => {
              setTo(e.target.value);
              resetPage();
            }}
            className={inputClass}
          />
        </div>
      </Card>

      <Card className="overflow-x-auto">
        <table className="w-full">
          <thead className="bg-gray-50/80 border-b border-gray-100">
            <tr>
              <th className={thClass}>Zaman</th>
              <th className={thClass}>Kullanıcı</th>
              <th className={thClass}>İşlem</th>
              <th className={thClass}>Kayıt</th>
              <th className={thClass}>Bölüm</th>
              <th className={thClass}>Gerekçe</th>
              <th className={thClass} />
            </tr>
          </thead>
          <tbody className="divide-y divide-gray-100">
            {isLoading && (
              <tr>
                <td className={tdClass} colSpan={7}>
                  Yükleniyor...
                </td>
              </tr>
            )}
            {data && data.items.length === 0 && (
              <tr>
                <td className={`${tdClass} text-gray-500`} colSpan={7}>
                  Kayıt bulunamadı.
                </td>
              </tr>
            )}
            {data?.items.map((log: AuditLogDto) => (
              <React.Fragment key={log.id}>
                <tr>
                  <td className={`${tdClass} whitespace-nowrap`}>{new Date(log.occurredAt).toLocaleString('tr-TR')}</td>
                  <td className={tdClass}>{log.actorFullName ?? 'Sistem'}</td>
                  <td className={tdClass}>{AUDIT_ACTION_LABELS[log.action] ?? log.action}</td>
                  <td className={tdClass}>
                    {log.entityType} #{log.entityId}
                  </td>
                  <td className={tdClass}>
                    {log.departmentId ? departmentNames.get(log.departmentId) ?? `#${log.departmentId}` : '—'}
                  </td>
                  <td className={tdClass}>{log.reason ?? '—'}</td>
                  <td className={tdClass}>
                    {(log.oldValuesJson || log.newValuesJson) && (
                      <button
                        type="button"
                        aria-expanded={expanded === log.id}
                        onClick={() => setExpanded(expanded === log.id ? null : log.id)}
                        className={secondaryButtonClass}
                      >
                        {expanded === log.id ? 'Gizle' : 'Ayrıntı'}
                      </button>
                    )}
                  </td>
                </tr>
                {expanded === log.id && (
                  <tr className="bg-gray-50/60">
                    <td colSpan={7} className="px-4 py-3">
                      <div className="grid grid-cols-1 md:grid-cols-2 gap-3 text-[11px]">
                        <div>
                          <div className="font-semibold text-gray-600 mb-1">Eski değer</div>
                          <pre className="whitespace-pre-wrap break-all text-gray-800">{formatJson(log.oldValuesJson) || '—'}</pre>
                        </div>
                        <div>
                          <div className="font-semibold text-gray-600 mb-1">Yeni değer</div>
                          <pre className="whitespace-pre-wrap break-all text-gray-800">{formatJson(log.newValuesJson) || '—'}</pre>
                        </div>
                      </div>
                    </td>
                  </tr>
                )}
              </React.Fragment>
            ))}
          </tbody>
        </table>
      </Card>

      {data && data.totalCount > 0 && (
        <div className="mt-4 flex items-center justify-between text-xs text-gray-600">
          <span>
            Toplam {data.totalCount} kayıt · Sayfa {data.page} / {totalPages}
          </span>
          <div className="flex gap-2">
            <button type="button" disabled={page <= 1} onClick={() => setPage(page - 1)} className={secondaryButtonClass}>
              Önceki
            </button>
            <button
              type="button"
              disabled={page >= totalPages}
              onClick={() => setPage(page + 1)}
              className={secondaryButtonClass}
            >
              Sonraki
            </button>
          </div>
        </div>
      )}
      {isFacultyManagement && <SystemLogsSection />}
    </AppLayout>
  );
};
