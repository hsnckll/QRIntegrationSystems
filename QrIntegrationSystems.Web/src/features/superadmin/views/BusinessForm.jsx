import React, { useState, useEffect } from "react"
import QRCode from "qrcode"
import { Icon, Button, Badge, Field, Thumb } from "../../../shared/components"
import { money, date, today, currentSub, days, photoData } from "../repository"
import PackageConfigFields, { validatePackageConfigs } from "./PackageConfigFields"

export default function BusinessForm({
  item,
  templates,
  packages = [],
  businesses,
  onSave,
  inline,
}) {
  const [x, setX] = useState(
    item || {
      id: crypto.randomUUID(),
      name: "",
      slug: "",
      owner: "",
      email: "",
      phone: "",
      address: "",
      template: "",
      active: true,
      deleted: false,
      logo: "",
      banner: "",
      createdAt: today(),
      subscriptionPlan: "3",
      subscriptionPrice: "2000",
      subscriptionMethod: "Havale",
      subscriptionNote: "İlk açılış paketi",
      packageIds: [],
      packageConfigs: {},
    },
  )
  const [error, setError] = useState("")
  const [saving, setSaving] = useState(false)
  useEffect(() => { if (item) setX(item) }, [item])
  const set = (k, v) => setX((prev) => ({ ...prev, [k]: v }))
  const dirty = JSON.stringify(item) !== JSON.stringify(x)

  return (
    <section className={inline == true ? "surface form-surface" : ""}>
      <form
        onSubmit={async (e) => {
          e.preventDefault()
          if (saving) return
          if (businesses.some((b) => b.id !== x.id && b.slug === x.slug)) {
            setError("Bu menü adresi başka bir işletmeye ait.")
            return
          }
          if (Boolean(x.name.trim()) == false || Boolean(x.owner.trim()) == false) {
            setError("İşletme ve yetkili adı gerekli.")
            return
          }
          let payloadToSave = x
          if (item == null && Array.isArray(packages) == true && packages.length > 0) {
            const selectedIds = Array.isArray(x.packageIds) == true ? x.packageIds : []
            const mapForCheck = {}
            for (const pid of selectedIds) {
              mapForCheck[pid] = {
                checked: true,
                config: x.packageConfigs?.[pid] || {},
              }
            }
            const pkgErr = validatePackageConfigs(packages, mapForCheck)
            if (Boolean(pkgErr) == true) {
              setError(pkgErr)
              return
            }
            payloadToSave = {
              ...x,
              packageSelections: selectedIds.map((pid) => ({
                packageId: pid,
                config: x.packageConfigs?.[pid] || {},
              })),
            }
          }
          setError("")
          setSaving(true)
          try { await onSave(payloadToSave) } finally { setSaving(false) }
        }}
      >
        <div className="form-body">
          <div className="form-grid">
            {[
              ["name", "İşletme adı"],
              ["owner", "İşletme sahibi"],
              ["email", "E-posta"],
              ["phone", "Telefon"],
            ].map(([k, label]) => (
              <Field
                key={k}
                label={label}
                value={x[k]}
                required={k !== "phone"}
                disabled={saving}
                type={k === "email" ? "email" : "text"}
                onChange={(e) => set(k, e.target.value)}
              />
            ))}
          </div>
          <Field label="Adres">
            <textarea
              disabled={saving}
              value={x.address}
              onChange={(e) => set("address", e.target.value)}
            />
          </Field>
          <Field
            label="Menü adresi (slug)"
            required
            pattern="[a-z0-9]+(?:-[a-z0-9]+)*"
            value={x.slug}
            disabled={saving || item != null}
            onChange={(e) => set("slug", e.target.value)}
            placeholder="ornek-restoran"
          />
          <p className="muted small">
            {item != null
              ? "E-posta değiştiğinde giriş kodları yeni adrese gönderilir ve işletmenin mevcut oturumları kapatılır. Menü adresi sabittir."
              : "Küçük harf, rakam ve tire kullanın. E-posta, işletme sahibinin giriş kodunu alacağı adrestir."}
          </p>
          {Boolean(item) == false && (
            <>
              <Field label="Menü şablonu (İsteğe bağlı)">
                <select
                  value={x.template || ""}
                  onChange={(e) => set("template", e.target.value)}
                  aria-label="Menü şablonu"
                >
                  <option value="">Şablon seçilmedi — menü yayında değil</option>
                  {templates.filter(t=>t.entryUrl).map(t => (
                    <option key={t.id} value={t.id}>
                      {t.name}
                    </option>
                  ))}
                </select>
              </Field>
              <p className="muted small">İşletme menüsü seçtiğiniz şablon tasarımı ile yayınlanacaktır.</p>

              <div
                style={{
                  marginTop: "18px",
                  marginBottom: "8px",
                  borderTop: "1px solid var(--border-color, #e5e7eb)",
                  paddingTop: "14px",
                }}
              >
                <strong
                  style={{
                    display: "block",
                    marginBottom: "10px",
                    fontSize: "14px",
                  }}
                >
                  Abonelik Başlangıç Paketi
                </strong>
                <div className="form-grid">
                  <Field label="Başlangıç paketi">
                    <select
                      value={x.subscriptionPlan || "3"}
                      onChange={(e) => {
                        const val = e.target.value
                        let price = "1800"
                        let method = "Havale"
                        if (val === "3") {
                          price = "2000"
                          method = "Havale"
                        } else if (val === "6") {
                          price = "4000"
                          method = "Havale"
                        } else if (val === "12") {
                          price = "7500"
                          method = "Kredi kartı"
                        }
                        setX((prev) => ({
                          ...prev,
                          subscriptionPlan: val,
                          subscriptionPrice: price,
                          subscriptionMethod: method,
                        }))
                      }}
                    >
                      <option value="3">3 Aylık Paket</option>
                      <option value="6">6 Aylık Paket</option>
                      <option value="12">1 Yıllık Paket (Tavsiye edilen)</option>
                    </select>
                  </Field>

                  <Field
                    label="Ödenen tutar (TL)"
                    type="number"
                    min="0"
                    value={x.subscriptionPrice ?? "0"}
                    onChange={(e) => set("subscriptionPrice", e.target.value)}
                  />
                </div>

                <div className="form-grid">
                  <Field label="Ödeme yöntemi">
                    <select
                      value={x.subscriptionMethod || "Havale"}
                      onChange={(e) => set("subscriptionMethod", e.target.value)}
                    >
                      <option value="Havale">Havale</option>
                      <option value="Kredi kartı">Kredi kartı</option>
                      <option value="Nakit">Nakit</option>
                      <option value="Ücretsiz / Deneme">Ücretsiz / Deneme</option>
                      <option value="Diğer">Diğer</option>
                    </select>
                  </Field>

                  <Field
                    label="Abonelik notu"
                    value={x.subscriptionNote || ""}
                    onChange={(e) => set("subscriptionNote", e.target.value)}
                    placeholder="Örn: İlk açılış paketi"
                  />
                </div>
              </div>

              {Array.isArray(packages) == true && packages.length > 0 && (
                <div
                  style={{
                    marginTop: "16px",
                    marginBottom: "8px",
                    borderTop: "1px solid var(--border-color, #e5e7eb)",
                    paddingTop: "14px",
                  }}
                >
                  <strong
                    style={{
                      display: "block",
                      marginBottom: "4px",
                      fontSize: "14px",
                    }}
                  >
                    Ek Paketler / Modüller (İsteğe bağlı)
                  </strong>
                  <p className="muted small" style={{ marginBottom: "10px" }}>
                    İşletmeye birden fazla özellik paketi tanımlayabilirsiniz. Seçtiğiniz pakete ait gerekli ayarlar hemen altında açılır; süresi ana abonelikle aynıdır.
                  </p>
                  <div style={{ display: "grid", gap: "8px" }}>
                    {packages.map((pkg) => {
                      const selectedIds = Array.isArray(x.packageIds) == true ? x.packageIds : []
                      const checked = selectedIds.includes(pkg.id) == true
                      const defaultCfg = {}
                      for (const field of pkg.configSchema || []) {
                        if (field.type !== "secret" && Boolean(field.defaultValue) == true) {
                          defaultCfg[field.key] = field.defaultValue
                        }
                      }
                      const currentCfg = { ...defaultCfg, ...(x.packageConfigs?.[pkg.id] || {}) }
                      return (
                        <div
                          key={pkg.id}
                          style={{
                            padding: "10px 12px",
                            borderRadius: "10px",
                            border:
                              checked == true
                                ? "1.5px solid var(--brand, #0756cf)"
                                : "1px solid var(--border-color, #e5e7eb)",
                            background:
                              checked == true ? "rgba(7, 86, 207, 0.05)" : "transparent",
                          }}
                        >
                          <label
                            style={{
                              display: "flex",
                              alignItems: "flex-start",
                              gap: "10px",
                              cursor: saving == true ? "not-allowed" : "pointer",
                            }}
                          >
                            <input
                              type="checkbox"
                              disabled={saving == true}
                              checked={checked}
                              onChange={() => {
                                const nextIds =
                                  checked == true
                                    ? selectedIds.filter((pid) => pid !== pkg.id)
                                    : [...selectedIds, pkg.id]
                                setX((prev) => ({
                                  ...prev,
                                  packageIds: nextIds,
                                  packageConfigs: {
                                    ...(prev.packageConfigs || {}),
                                    ...(checked == false && prev.packageConfigs?.[pkg.id] == null
                                      ? { [pkg.id]: defaultCfg }
                                      : {}),
                                  },
                                }))
                              }}
                              style={{
                                width: "16px",
                                height: "16px",
                                marginTop: "2px",
                                accentColor: "var(--brand, #0756cf)",
                              }}
                            />
                            <div style={{ minWidth: 0 }}>
                              <strong style={{ display: "block", fontSize: "13.5px" }}>
                                {pkg.name}
                              </strong>
                              {Boolean(pkg.description) == true && (
                                <small className="muted" style={{ display: "block", marginTop: "2px" }}>
                                  {pkg.description}
                                </small>
                              )}
                            </div>
                          </label>
                          {checked == true && (
                            <PackageConfigFields
                              pkg={pkg}
                              values={currentCfg}
                              disabled={saving == true}
                              idPrefix="bf"
                              onChange={(nextCfg) =>
                                setX((prev) => ({
                                  ...prev,
                                  packageConfigs: {
                                    ...(prev.packageConfigs || {}),
                                    [pkg.id]: nextCfg,
                                  },
                                }))
                              }
                            />
                          )}
                        </div>
                      )
                    })}
                  </div>
                </div>
              )}
            </>
          )}
          {Boolean(error) == true && <p className="error">{error}</p>}
        </div>
        <div className="modal-actions">
          {inline == true && (
            <Button
              type="button"
              disabled={saving || dirty == false}
              onClick={() => setX(item)}
            >
              Vazgeç
            </Button>
          )}
          <Button
            kind="primary"
            type="submit"
            disabled={saving || (inline == true && dirty == false)}
          >
            {saving ? "Kaydediliyor…" : Boolean(item) == true ? "Bilgileri kaydet" : "İşletmeyi oluştur"}
          </Button>
        </div>
      </form>
    </section>
  )
}
