import React, { useMemo, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { KeyRound, Pencil, UserPlus } from 'lucide-react';
import {
  Alert,
  Card,
  Field,
  Modal,
  SectionHeader,
  dangerButtonClass,
  inputClass,
  primaryButtonClass,
  secondaryButtonClass,
  tdClass,
  thClass,
} from '../PanelShell';
import { TemporaryPasswordModal, type TemporaryPasswordInfo } from '../TemporaryPasswordModal';
import { departmentsApi, extractErrorMessage, facultyAccountsApi } from '../../api/client';
import { useAuth } from '../../context/AuthContext';
import type { CreateHeadAccountRequest, UserDto } from '../../types';

interface AccountForm {
  personnelId: string;
  fullName: string;
  title: string;
  email: string;
  /** 0: kadro bölümü yok. */
  homeDepartmentId: number;
  headOfDepartmentId: number | null;
}

const emptyForm = (): AccountForm => ({
  personnelId: '',
  fullName: '',
  title: '',
  email: '',
  homeDepartmentId: 0,
  headOfDepartmentId: null,
});

const badgeClass = 'px-1.5 py-0.5 rounded bg-amber-50 border border-amber-200 text-[10px] font-semibold text-amber-800';
const mutedBadgeClass = 'px-1.5 py-0.5 rounded bg-gray-50 border border-gray-200 text-[10px] font-medium text-gray-600';

/**
 * Dekanlık Paneli → Kurumsal Hesaplar. Dekanlık Bölüm Paneli'ne erişemediği için kendi yönettiği hesaplar buradadır:
 * Dekanlık ve bölüm başkanı hesapları, Dekanlık'ın açtığı başkan adayları (rol verilmemiş olsa da) ve kadro bölümü
 * olmayan hesaplar. Sistem Admini hesapları Sistem Admini tarafından yönetilir. Rol atama Kurumsal Roller sekmesindedir.
 */
export const InstitutionalAccountsSection: React.FC = () => {
  const queryClient = useQueryClient();
  const { user: currentUser } = useAuth();
  const [error, setError] = useState<string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);
  const [search, setSearch] = useState('');
  const [editing, setEditing] = useState<UserDto | 'new' | null>(null);
  const [form, setForm] = useState<AccountForm>(emptyForm());
  const [tempPassword, setTempPassword] = useState<TemporaryPasswordInfo | null>(null);

  const { data: accounts = [], isLoading } = useQuery({
    queryKey: ['faculty-accounts'],
    queryFn: () => facultyAccountsApi.listAccounts(),
  });
  const { data: departments = [] } = useQuery({ queryKey: ['departments'], queryFn: () => departmentsApi.list() });
  const activeDepartments = useMemo(() => departments.filter((d) => d.isActive), [departments]);
  const departmentName = (id: number) => departments.find((d) => d.id === id)?.name ?? `#${id}`;

  const visible = useMemo(() => {
    const q = search.trim().toLocaleLowerCase('tr-TR');
    return q
      ? accounts.filter(
          (u) =>
            u.fullName.toLocaleLowerCase('tr-TR').includes(q) ||
            u.email.toLowerCase().includes(q) ||
            u.personnelId.toLocaleLowerCase('tr-TR').includes(q)
        )
      : accounts;
  }, [accounts, search]);

  const invalidate = () => {
    queryClient.invalidateQueries({ queryKey: ['faculty-accounts'] });
    queryClient.invalidateQueries({ queryKey: ['departments'] });
    queryClient.invalidateQueries({ queryKey: ['role-assignments'] });
    queryClient.invalidateQueries({ queryKey: ['user-directory'] });
  };

  const saveMutation = useMutation({
    mutationFn: async () => {
      const base = {
        personnelId: form.personnelId,
        fullName: form.fullName,
        title: form.title.trim() || null,
        email: form.email,
      };
      if (editing && editing !== 'new') {
        await facultyAccountsApi.updateAccount(editing.id, { ...base, homeDepartmentId: form.homeDepartmentId || null });
        return null;
      }
      const request: CreateHeadAccountRequest = {
        ...base,
        homeDepartmentId: form.homeDepartmentId,
        headOfDepartmentId: form.headOfDepartmentId || null,
      };
      return facultyAccountsApi.createHeadCandidate(request);
    },
    onSuccess: (created) => {
      setError(null);
      setEditing(null);
      invalidate();
      saveMutation.reset();
      if (created) {
        setSuccess(
          created.user.headOfDepartmentIds.length > 0
            ? `${created.user.fullName} için hesap açıldı ve bölüm başkanı olarak atandı.`
            : `${created.user.fullName} için başkan adayı hesabı açıldı. Başkanlık rolünü Kurumsal Roller sekmesinden verebilirsiniz.`
        );
        setTempPassword({
          fullName: created.user.fullName,
          email: created.user.email,
          password: created.temporaryPassword,
          expiresAt: created.temporaryPasswordExpiresAt,
        });
      }
    },
    onError: (err) => setError(extractErrorMessage(err, 'Hesap kaydedilemedi.')),
  });

  const activeMutation = useMutation({
    mutationFn: (u: UserDto) =>
      u.isActive ? facultyAccountsApi.deactivateAccount(u.id) : facultyAccountsApi.activateAccount(u.id),
    onSuccess: () => {
      setError(null);
      invalidate();
    },
    onError: (err) => setError(extractErrorMessage(err, 'Hesap durumu değiştirilemedi.')),
  });

  const deleteMutation = useMutation({
    mutationFn: (u: UserDto) => facultyAccountsApi.deleteAccount(u.id),
    onSuccess: () => {
      setError(null);
      invalidate();
    },
    onError: (err) => setError(extractErrorMessage(err, 'Hesap silinemedi.')),
  });

  const resetMutation = useMutation({
    mutationFn: (u: UserDto) => facultyAccountsApi.resetAccountPassword(u.id),
    onSuccess: (res, u) => {
      setError(null);
      resetMutation.reset();
      setTempPassword({ fullName: u.fullName, email: u.email, password: res.temporaryPassword, expiresAt: res.expiresAt });
    },
    onError: (err) => setError(extractErrorMessage(err, 'Geçici şifre oluşturulamadı.')),
  });

  const openEditor = (u: UserDto | 'new') => {
    setError(null);
    setForm(
      u === 'new'
        ? emptyForm()
        : {
            personnelId: u.personnelId,
            fullName: u.fullName,
            title: u.title ?? '',
            email: u.email,
            homeDepartmentId: u.homeDepartmentId ?? 0,
            headOfDepartmentId: null,
          }
    );
    setEditing(u);
  };

  return (
    <div>
      <SectionHeader
        title="Kurumsal Hesaplar"
        description="Dekanlık ve bölüm başkanı hesapları, başkan adayları ve kadro bölümü olmayan hesaplar. Hesap açabilir, düzenleyebilir, 72 saat geçerli geçici şifre verebilir ve pasifleştirebilirsiniz. Rol atama ve kaldırma Kurumsal Roller sekmesindedir; Sistem Admini hesaplarını Sistem Admini yönetir."
        actions={
          <button type="button" onClick={() => openEditor('new')} className={primaryButtonClass}>
            <UserPlus className="w-4 h-4" />
            Başkan Adayına Hesap Aç
          </button>
        }
      />
      {!editing && <Alert kind="error" message={error} onClose={() => setError(null)} />}
      <Alert kind="success" message={success} onClose={() => setSuccess(null)} />

      <input
        type="search"
        aria-label="Hesap ara"
        placeholder="Ad, e-posta veya personel no ile ara"
        value={search}
        onChange={(e) => setSearch(e.target.value)}
        className={`${inputClass} mb-4 max-w-sm`}
      />

      <Card className="overflow-x-auto">
        <table className="w-full">
          <thead className="bg-gray-50/80 border-b border-gray-100">
            <tr>
              <th className={thClass}>Ad Soyad</th>
              <th className={thClass}>E-posta / Personel No</th>
              <th className={thClass}>Rol</th>
              <th className={thClass}>Kadro Bölümü</th>
              <th className={thClass}>Durum</th>
              <th className={thClass}>İşlemler</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-gray-100">
            {isLoading && (
              <tr>
                <td className={tdClass} colSpan={6}>
                  Yükleniyor...
                </td>
              </tr>
            )}
            {!isLoading && visible.length === 0 && (
              <tr>
                <td className={`${tdClass} text-gray-500`} colSpan={6}>
                  Hesap bulunamadı.
                </td>
              </tr>
            )}
            {visible.map((u) => (
              <tr key={u.id} className={u.isActive ? '' : 'opacity-60'}>
                <td className={tdClass}>
                  <div className="font-semibold">
                    {u.title ? `${u.title} ` : ''}
                    {u.fullName}
                  </div>
                  {u.mustChangePassword && (
                    <span className={`mt-1 inline-block ${mutedBadgeClass}`}>Şifre değişikliği bekleniyor</span>
                  )}
                </td>
                <td className={tdClass}>
                  <div>{u.email}</div>
                  <div className="text-gray-500">{u.personnelId}</div>
                </td>
                <td className={tdClass}>
                  <div className="flex flex-wrap gap-1">
                    {u.isFacultyManagement && <span className={badgeClass}>Dekanlık</span>}
                    {u.headOfDepartmentIds.map((id) => (
                      <span key={id} className={badgeClass}>
                        Bölüm Başkanı ({departmentName(id)})
                      </span>
                    ))}
                    {u.isHeadCandidate && !u.isFacultyManagement && u.headOfDepartmentIds.length === 0 && (
                      <span className={mutedBadgeClass}>Başkan adayı (rol verilmedi)</span>
                    )}
                    {!u.isHeadCandidate && !u.isFacultyManagement && u.headOfDepartmentIds.length === 0 && (
                      <span className={mutedBadgeClass}>Rol yok</span>
                    )}
                  </div>
                </td>
                <td className={tdClass}>{u.homeDepartmentName ?? '—'}</td>
                <td className={tdClass}>{u.isActive ? 'Aktif' : 'Pasif'}</td>
                <td className={tdClass}>
                  <div className="flex flex-wrap gap-1.5">
                    <button type="button" onClick={() => openEditor(u)} className={secondaryButtonClass}>
                      <Pencil className="w-3.5 h-3.5" />
                      Düzenle
                    </button>
                    {u.isActive && (
                      <button
                        type="button"
                        disabled={resetMutation.isPending}
                        onClick={() => {
                          if (window.confirm(`${u.fullName} için yeni geçici şifre oluşturulsun mu? Mevcut şifresi geçersiz olur.`)) {
                            resetMutation.mutate(u);
                          }
                        }}
                        className={secondaryButtonClass}
                      >
                        <KeyRound className="w-3.5 h-3.5" />
                        Geçici Şifre
                      </button>
                    )}
                    {u.id !== currentUser?.id && (
                      <button
                        type="button"
                        disabled={activeMutation.isPending}
                        onClick={() => {
                          if (!u.isActive || window.confirm(`${u.fullName} pasifleştirilsin mi? Pasif kullanıcı giriş yapamaz.`)) {
                            activeMutation.mutate(u);
                          }
                        }}
                        className={u.isActive ? dangerButtonClass : secondaryButtonClass}
                      >
                        {u.isActive ? 'Pasifleştir' : 'Aktifleştir'}
                      </button>
                    )}
                    {u.id !== currentUser?.id && (
                      <button
                        type="button"
                        disabled={deleteMutation.isPending}
                        onClick={() => {
                          if (window.confirm(`${u.fullName} kalıcı olarak silinsin mi? Bu işlem geri alınamaz.`)) {
                            deleteMutation.mutate(u);
                          }
                        }}
                        className={dangerButtonClass}
                      >
                        Sil
                      </button>
                    )}
                  </div>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </Card>

      {editing && (
        <Modal title={editing === 'new' ? 'Başkan Adayına Hesap Aç' : 'Hesabı Düzenle'} onClose={() => setEditing(null)}>
          <Alert kind="error" message={error} />
          <form
            className="space-y-4"
            onSubmit={(e) => {
              e.preventDefault();
              saveMutation.mutate();
            }}
          >
            <Field label="Personel No" htmlFor="account-pid">
              <input
                id="account-pid"
                required
                maxLength={20}
                pattern="[0-9A-Za-z]+"
                value={form.personnelId}
                onChange={(e) => setForm({ ...form, personnelId: e.target.value })}
                className={inputClass}
              />
            </Field>
            <Field label="Unvan" htmlFor="account-title">
              <input
                id="account-title"
                maxLength={100}
                placeholder="Örn: Prof. Dr."
                value={form.title}
                onChange={(e) => setForm({ ...form, title: e.target.value })}
                className={inputClass}
              />
            </Field>
            <Field label="Ad Soyad" htmlFor="account-name">
              <input
                id="account-name"
                required
                maxLength={150}
                value={form.fullName}
                onChange={(e) => setForm({ ...form, fullName: e.target.value })}
                className={inputClass}
              />
            </Field>
            <Field label="E-posta" htmlFor="account-email">
              <input
                id="account-email"
                type="email"
                required
                maxLength={150}
                value={form.email}
                onChange={(e) => setForm({ ...form, email: e.target.value })}
                className={inputClass}
              />
            </Field>
            <Field label="Kadro Bölümü" htmlFor="account-home-dept">
              <select
                id="account-home-dept"
                required={editing === 'new'}
                value={form.homeDepartmentId || ''}
                onChange={(e) => setForm({ ...form, homeDepartmentId: Number(e.target.value) })}
                className={inputClass}
              >
                <option value="">{editing === 'new' ? 'Seçin' : 'Kadro bölümü yok'}</option>
                {activeDepartments.map((d) => (
                  <option key={d.id} value={d.id}>
                    {d.name}
                  </option>
                ))}
              </select>
            </Field>
            {editing === 'new' && (
              <Field label="Başkan olarak ata" htmlFor="account-assign-dept">
                <select
                  id="account-assign-dept"
                  value={form.headOfDepartmentId ?? ''}
                  onChange={(e) =>
                    setForm({ ...form, headOfDepartmentId: e.target.value === '' ? null : Number(e.target.value) })
                  }
                  className={inputClass}
                >
                  <option value="">Şimdi atama (aday listede kalır, Kurumsal Roller'den sonra atanır)</option>
                  {activeDepartments.map((d) => (
                    <option key={d.id} value={d.id} disabled={!!d.headUserId}>
                      {d.name}
                      {d.headFullName ? ` (başkan: ${d.headFullName})` : ''}
                    </option>
                  ))}
                </select>
              </Field>
            )}
            <div className="flex justify-end gap-2 pt-2">
              <button type="button" onClick={() => setEditing(null)} className={secondaryButtonClass}>
                İptal
              </button>
              <button type="submit" disabled={saveMutation.isPending} className={primaryButtonClass}>
                {saveMutation.isPending ? 'Kaydediliyor...' : editing === 'new' ? 'Hesap Aç' : 'Kaydet'}
              </button>
            </div>
          </form>
        </Modal>
      )}

      <TemporaryPasswordModal info={tempPassword} onClose={() => setTempPassword(null)} />
    </div>
  );
};
