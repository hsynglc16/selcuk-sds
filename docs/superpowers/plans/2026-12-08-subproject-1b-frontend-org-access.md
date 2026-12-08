# Alt Proje 1B — Organizasyon ve Yetki Modeli (Frontend) Uygulama Planı

> Spec: `docs/superpowers/specs/2026-12-08-sds-v2-system-design.md` §B.4 (Frontend), §B.5, §B.6.
> Ön koşul: Plan 1A (backend) tamamlandı.

**Hedef:** Frontend'i 1A'nın yeni API'sine taşımak. Menü ve rotalar rol yerine `/api/me/profile` profiline göre açılır. Dekanlık Paneli, Bölüm Paneli, Ders Ekibi ve Denetim Kayıtları ekranları eklenir.

## Eski → yeni eşleme

| Eski (frontend) | Yeni (backend) |
|---|---|
| `GET /auth/me` → `role` | `UserInfoDto` (`role` yok; `isFacultyManagement`, `title`, `homeDepartment*`) |
| `LoginResponse.role` | yok. Profil `GET /me/profile` ile alınır. |
| `GET /courses`, `/courses/academic-years` | `GET /offerings?termId=&mine=` + `GET /terms` |
| `GET /courses/{id}` | `GET /offerings/{id}` |
| `POST /courses`, `PUT/DELETE /courses/{id}` | `POST/PUT /catalog-courses` + `POST /offerings` (Bölüm Paneli) |
| `GET /courses/{id}/exams` | `GET /offerings/{id}/exams` |
| `POST /exams` `{courseId,...}` | `POST /offerings/{id}/exams` `{examType,...}` |
| `GET /courses/{id}/term-evaluation[/export-excel]` | `GET /offerings/{id}/term-evaluation[/export-excel]` |
| `GET /courses/bologna-outcomes` | `GET /catalog-courses/bologna-outcomes` |
| `GET /courses/{id}/bologna-outcomes` | kaldırıldı; sınav düzeyi `GET /exams/{id}/bologna-outcomes` kalır |
| `/admin/users*`, `grant-admin`/`revoke-admin` | `/users` (+`/directory`, `/activate`, `/deactivate`, `/reset-password`) + `/role-assignments` |
| `/admin/password-resets*` (`newPassword`) | `/password-resets*` (`temporaryPassword`, `expiresAt`) |
| `CreateUserResponse.initialPassword` | `temporaryPassword`, `temporaryPasswordExpiresAt` |
| `ExamSummaryDto/ExamAnalysisResponse/TermEvaluationResponse.courseId` | `offeringId` (`LearningOutcomeDto.courseId` aynı kalır) |
| Not güncellemesi | Kapalı dönemde `reason` zorunlu (`REASON_REQUIRED`) |
| — | `GET /audit-logs` → `PagedResult<AuditLogDto>` |
| Rotalar `/courses/:courseId/...` | `/offerings/:offeringId/...` |
| `/admin` | `/faculty` (Dekanlık), `/department` (Bölüm), `/audit-logs` |

## Görevler

1. **Tipler ve API katmanı:** C# kayıtlarından birebir `types/index.ts`; `client.ts` içinde `meApi`, `termsApi`, `departmentsApi`, `roleAssignmentsApi`, `usersApi`, `passwordResetsApi`, `catalogCoursesApi`, `offeringsApi`, `auditLogsApi`, `settingsApi`. 401 + `SESSION_STALE`/`USER_INACTIVE`/`USER_NOT_FOUND` → oturumu kapatan interceptor.
2. **Saf yetki yardımcıları** (`src/lib/access.ts`): `buildNavItems(profile)`, `getOfferingCapabilities(profile, offering)`. Kurallar: yazma = atanmış + dönem Active; düzeltme = Sorumlu + dönem Closed (gerekçeli); yardımcı atama = Sorumlu (Archived hariç); sorumlu atama = Dekanlık veya bölüm başkanı (Archived hariç).
3. **AuthContext:** profil React Query'de (`['me-profile']`), login sonrası çekilir; `isFacultyManagement`, `headOfDepartments`, `hasManagementAccess`.
4. **Rotalar ve AppLayout:** profile göre menü; eski `Admin` yönlendirmeleri kaldırılır.
5. **Dashboard:** dönem seçici, "Derslerim / Kapsamımdaki dersler" görünümü, Sorumlu/Yardımcı rozetleri. Eski "Yeni Ders Ekle" ve ders silme kaldırılır (Bölüm Paneli'ne taşınır).
6. **OfferingDetailPage:** sınav kartları yeteneklere göre; "Ders Ekibi" sekmesi (yardımcı ekle/kaldır, sorumlu ekle/kaldır).
7. **ExamWizard / ExamAnalysis / TermEvaluation:** yalnızca id/rota/`reason` değişikliği.
8. **TemporaryPasswordModal:** şifre yalnızca yerel state'te, bir kez gösterilir, kopyalama butonu; kapanınca temizlenir.
9. **Dekanlık Paneli** (`/faculty`): dönemler (oluştur/ilerlet), bölümler (oluştur/düzenle), kurumsal roller (ata/kaldır), fakülte ayarları (not politikası + optik şablon paneli).
10. **Bölüm Paneli** (`/department`): kullanıcılar, şifre talepleri, katalog dersler, ders açılışları + sorumlu atama.
11. **Denetim Kayıtları** (`/audit-logs`): sayfalı, filtreli tablo.
12. **Testler (Vitest):** menü görünürlüğü (profil başına), offering yetenekleri, geçici şifre modalının tek gösterimi; eski `role` testinin uyarlanması.
13. **Doğrulama:** `npm run build`, `vitest`, `dotnet test`, Playwright ile canlı uçtan uca tur (dean, ogretim, ahmet, zeynep). Seed'deki 2026-2027 Güz dönemi **ilerletilmez**; dönem ilerletme için geçici bir dönem açılır.
