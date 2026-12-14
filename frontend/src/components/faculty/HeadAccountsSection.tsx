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

const emptyForm = (): CreateHeadAccountRequest => ({
  personnelId: '',
  fullName: '',
  title: '',
  email: '',
  homeDepartmentId: 0,
  headOfDepartmentId: null,
});

/**
 * Dekanlık Paneli → Başkan Hesapları. Dekanlık Bölüm Paneli'ne erişemediği için başkan adaylarına hesap açma ve
 * mevcut bölüm başkanlarının hesaplarını yönetme buradadır. Rol atama/kaldırma Kurumsal Roller sekmesinde kalır.
 */
export const HeadAccountsSection: React.FC = () => {
  const queryClient = useQueryClient();
  const { user: currentUser } = useAuth();
  const [error, setError] = useState<string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);
  const [editing, setEditing] = useState<UserDto | 'new' | null>(null);
  const [form, setForm] = useState<CreateHeadAccountRequest>(emptyForm());
  const [tempPassword, setTempPassword] = useState<TemporaryPasswordInfo | null>(null);

  const { data: heads = [], isLoading } = useQuery({
    queryKey: ['faculty-head-accounts'],
    queryFn: () => facultyAccountsApi.listHeads(),
  });
  const { data: departments = [] } = useQuery({ queryKey: ['departments'], queryFn: () => departmentsApi.list() });
  const activeDepartments = useMemo(() => departments.filter((d) => d.isActive), [departments]);
  const departmentName = (id: number) => departments.find((d) => d.id === id)?.name ?? `#${id}`;

  const invalidate = () => {
    queryClient.invalidateQueries({ queryKey: ['faculty-head-accounts'] });
    queryClient.invalidateQueries({ queryKey: ['departments'] });
    queryClient.invalidateQueries({ queryKey: ['role-assignments'] });
    queryClient.invalidateQueries({ queryKey: ['user-directory'] });
  };

  const saveMutation = useMutation({
    mutationFn: async () => {
      const base = {
        personnelId: form.personnelId,
        fullName: form.fullName,
        title: form.title?.trim() || null,
        email: form.email,
        homeDepartmentId: form.homeDepartmentId,
      };
      if (editing && editing !== 'new') {
        await facultyAccountsApi.updateHead(editing.id, base);
        return null;
      }
      return facultyAccountsApi.createHead({ ...base, headOfDepartmentId: form.headOfDepartmentId || null });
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
            : `${created.user.fullName} için hesap açıldı. Başkanlık rolünü Kurumsal Roller sekmesinden verebilirsiniz.`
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
      u.isActive ? facultyAccountsApi.deactivateHead(u.id) : facultyAccountsApi.activateHead(u.id),
    onSuccess: () => {
      setError(null);
      invalidate();
    },
    onError: (err) => setError(extractErrorMessage(err, 'Hesap durumu değiştirilemedi.')),
  });

  const resetMutation = useMutation({
    mutationFn: (u: UserDto) => facultyAccountsApi.resetHeadPassword(u.id),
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
        title="Başkan Hesapları"
        description="Başkan adaylarına 72 saat geçerli geçici şifreyle hesap açın; mevcut bölüm başkanlarının hesaplarını düzenleyin, geçici şifre verin veya pasifleştirin. Rol atama ve kaldırma Kurumsal Roller sekmesindedir."
        actions={
          <button type="button" onClick={() => openEditor('new')} className={primaryButtonClass}>
            <UserPlus className="w-4 h-4" />
            Başkan Adayına Hesap Aç
          </button>
        }
      />
      {!editing && <Alert kind="error" message={error} onClose={() => setError(null)} />}
      <Alert kind="success" message={success} onClose={() => setSuccess(null)} />

      <Card className="overflow-x-auto">
        <table className="w-full">
          <thead className="bg-gray-50/80 border-b border-gray-100">
            <tr>
              <th className={thClass}>Ad Soyad</th>
              <th className={thClass}>E-posta / Personel No</th>
              <th className={thClass}>Başkanı Olduğu Bölüm</th>
              <th className={thClass}>Durum</th>
              <th className={thClass}>İşlemler</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-gray-100">
            {isLoading && (
              <tr>
                <td className={tdClass} colSpan={5}>
                  Yükleniyor...
                </td>
              </tr>
            )}
            {!isLoading && heads.length === 0 && (
              <tr>
                <td className={`${tdClass} text-gray-500`} colSpan={5}>
                  Aktif bölüm başkanı yok.
                </td>
              </tr>
            )}
            {heads.map((u) => (
              <tr key={u.id} className={u.isActive ? '' : 'opacity-60'}>
                <td className={tdClass}>
                  <div className="font-semibold">
                    {u.title ? `${u.title} ` : ''}
                    {u.fullName}
                  </div>
                  {u.mustChangePassword && (
                    <span className="mt-1 inline-block px-1.5 py-0.5 rounded bg-gray-50 border border-gray-200 text-[10px] font-medium text-gray-600">
                      Şifre değişikliği bekleniyor
                    </span>
                  )}
                </td>
                <td className={tdClass}>
                  <div>{u.email}</div>
                  <div className="text-gray-500">{u.personnelId}</div>
                </td>
                <td className={tdClass}>{u.headOfDepartmentIds.map(departmentName).join(', ')}</td>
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
                  </div>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </Card>

      {editing && (
        <Modal
          title={editing === 'new' ? 'Başkan Adayına Hesap Aç' : 'Başkan Hesabını Düzenle'}
          onClose={() => setEditing(null)}
        >
          <Alert kind="error" message={error} />
          <form
            className="space-y-4"
            onSubmit={(e) => {
              e.preventDefault();
              saveMutation.mutate();
            }}
          >
            <Field label="Personel No" htmlFor="head-pid">
              <input
                id="head-pid"
                required
                maxLength={20}
                pattern="[0-9A-Za-z]+"
                value={form.personnelId}
                onChange={(e) => setForm({ ...form, personnelId: e.target.value })}
                className={inputClass}
              />
            </Field>
            <Field label="Unvan" htmlFor="head-title">
              <input
                id="head-title"
                maxLength={100}
                placeholder="Örn: Prof. Dr."
                value={form.title ?? ''}
                onChange={(e) => setForm({ ...form, title: e.target.value })}
                className={inputClass}
              />
            </Field>
            <Field label="Ad Soyad" htmlFor="head-name">
              <input
                id="head-name"
                required
                maxLength={150}
                value={form.fullName}
                onChange={(e) => setForm({ ...form, fullName: e.target.value })}
                className={inputClass}
              />
            </Field>
            <Field label="E-posta" htmlFor="head-email">
              <input
                id="head-email"
                type="email"
                required
                maxLength={150}
                value={form.email}
                onChange={(e) => setForm({ ...form, email: e.target.value })}
                className={inputClass}
              />
            </Field>
            <Field label="Kadro Bölümü" htmlFor="head-home-dept">
              <select
                id="head-home-dept"
                required
                value={form.homeDepartmentId || ''}
                onChange={(e) => setForm({ ...form, homeDepartmentId: Number(e.target.value) })}
                className={inputClass}
              >
                <option value="">Seçin</option>
                {activeDepartments.map((d) => (
                  <option key={d.id} value={d.id}>
                    {d.name}
                  </option>
                ))}
              </select>
            </Field>
            {editing === 'new' && (
              <Field label="Başkan olarak ata" htmlFor="head-assign-dept">
                <select
                  id="head-assign-dept"
                  value={form.headOfDepartmentId ?? ''}
                  onChange={(e) =>
                    setForm({ ...form, headOfDepartmentId: e.target.value === '' ? null : Number(e.target.value) })
                  }
                  className={inputClass}
                >
                  <option value="">Şimdi atama (Kurumsal Roller'den sonra atanır)</option>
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
