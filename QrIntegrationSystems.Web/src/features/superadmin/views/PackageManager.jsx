import React, { useEffect, useMemo, useState } from "react"
import { Button, Badge } from "../../../shared/components"
import { date, days } from "../repository"
import PackageConfigFields, { validatePackageConfigs } from "./PackageConfigFields"

function buildDefaultsForPackage(pkg) {
  const out = {}
  for (const field of pkg?.configSchema || []) {
    if (field.type !== "secret" && Boolean(field.defaultValue) == true) {
      out[field.key] = field.defaultValue
    }
  }
  return out
}

function buildInitialSelection(business, packages) {
  const map = {}
  const catalogById = new Map((packages || []).map((p) => [p.id, p]))
  const assigned = Array.isArray(business?.packages) == true ? business.packages : []
  for (const bp of assigned) {
    if (bp.active == true) {
      const defaults = buildDefaultsForPackage(catalogById.get(bp.packageId))
      map[bp.packageId] = {
        checked: true,
        config: { ...defaults, ...(bp.config || {}) },
      }
    }
  }
  return map
}

function serializeSelection(map) {
  return JSON.stringify(
    Object.keys(map)
      .map(Number)
      .filter((id) => map[id]?.checked == true)
      .sort((a, b) => a - b)
      .map((id) => {
        const cfg = map[id]?.config || {}
        const normalized = {}
        for (const k of Object.keys(cfg).sort()) {
          const val = String(cfg[k] ?? "").trim()
          if (Boolean(val) == true) {
            normalized[k] = val
          }
        }
        return { packageId: id, config: normalized }
      }),
  )
}

export default function PackageManager({ business, subscription = null, packages = [], onSave }) {
  const [selection, setSelection] = useState(() => buildInitialSelection(business, packages))
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState("")

  useEffect(() => {
    setSelection(buildInitialSelection(business, packages))
    setError("")
  }, [business, packages])

  const initialKey = useMemo(
    () => serializeSelection(buildInitialSelection(business, packages)),
    [business, packages],
  )
  const currentKey = useMemo(() => serializeSelection(selection), [selection])
  const dirty = initialKey !== currentKey

  const assignedMap = useMemo(() => {
    const out = new Map()
    for (const bp of business?.packages || []) {
      out.set(bp.packageId, bp)
    }
    return out
  }, [business])

  const secretHintsById = useMemo(() => {
    const out = {}
    for (const bp of business?.packages || []) {
      if (bp.secretHints && typeof bp.secretHints === "object") {
        out[bp.packageId] = bp.secretHints
      }
    }
    return out
  }, [business])

  const remainingDays = subscription?.end ? days(subscription.end) : null
  const hasActiveSubscription = subscription != null && remainingDays != null && remainingDays >= 0

  function togglePackage(pkg) {
    setSelection((prev) => {
      const current = prev[pkg.id]
      const nextChecked = current?.checked == true ? false : true
      return {
        ...prev,
        [pkg.id]: {
          checked: nextChecked,
          config: current?.config || buildDefaultsForPackage(pkg),
        },
      }
    })
    setError("")
  }

  function updateConfig(pkgId, nextConfig) {
    setSelection((prev) => ({
      ...prev,
      [pkgId]: {
        checked: true,
        config: nextConfig,
      },
    }))
    setError("")
  }

  async function handleSubmit(event) {
    event.preventDefault()
    if (saving == true || dirty == false) return

    const validationError = validatePackageConfigs(packages, selection, secretHintsById)
    if (Boolean(validationError) == true) {
      setError(validationError)
      return
    }

    setSaving(true)
    setError("")
    try {
      const payload = Object.keys(selection)
        .map(Number)
        .filter((id) => selection[id]?.checked == true)
        .sort((a, b) => a - b)
        .map((id) => ({
          packageId: id,
          config: selection[id]?.config || {},
        }))
      const ok = await onSave(payload)
      if (ok === false) {
        setError("Paket ayarları kaydedilemedi. Lütfen girdiğiniz bilgileri kontrol edin.")
      }
    } catch (err) {
      setError(err?.message || "Paket ayarları kaydedilemedi.")
    } finally {
      setSaving(false)
    }
  }

  const activeCount = Object.values(selection).filter((entry) => entry?.checked == true).length

  return (
    <section className="surface form-surface">
      <form onSubmit={handleSubmit}>
        <div className="form-body">
          <div className="section-top" style={{ marginBottom: "12px" }}>
            <div>
              <h2>Paket ve modül yönetimi</h2>
              <p>
                Seçilen her paketin gerekli ayar alanları otomatik olarak altında açılır. Paketlerin
                süresi ayrı tutulmaz; doğrudan işletmenin ana aboneliğiyle birlikte geçerlidir.
              </p>
            </div>
            <Badge active={activeCount > 0 && hasActiveSubscription == true}>
              {activeCount > 0
                ? hasActiveSubscription == true
                  ? `${activeCount} aktif paket`
                  : `${activeCount} paket (abonelik bekliyor)`
                : "Standart menü"}
            </Badge>
          </div>

          {/* Abonelik Süresi Senkron Bilgi Kutusu */}
          <div
            style={{
              marginBottom: "14px",
              padding: "10px 14px",
              borderRadius: "10px",
              fontSize: "13px",
              display: "flex",
              alignItems: "center",
              justifyContent: "space-between",
              gap: "10px",
              flexWrap: "wrap",
              background:
                hasActiveSubscription == true
                  ? "rgba(7, 86, 207, 0.06)"
                  : "rgba(245, 158, 11, 0.12)",
              border:
                hasActiveSubscription == true
                  ? "1px solid rgba(7, 86, 207, 0.22)"
                  : "1px solid rgba(245, 158, 11, 0.35)",
              color: hasActiveSubscription == true ? "#1e3a8a" : "#92400e",
            }}
          >
            {hasActiveSubscription == true ? (
              <>
                <span>
                  <strong>Abonelik süresiyle senkron:</strong> Seçili paketler{" "}
                  <strong>{date(subscription.end)}</strong> tarihine kadar geçerlidir.
                </span>
                <span style={{ fontWeight: 600 }}>{remainingDays} gün kaldı</span>
              </>
            ) : (
              <span>
                <strong>Aktif abonelik yok:</strong> Paketleri şimdiden tanımlayabilirsiniz;
                ancak aktif bir abonelik eklenene/yenilenene kadar müşteri menüsünde otomatik
                kapalı kalır.
              </span>
            )}
          </div>

          {packages.length === 0 ? (
            <p className="muted">Sistemde tanımlı aktif bir ek paket bulunmuyor.</p>
          ) : (
            <div style={{ display: "grid", gap: "12px" }}>
              {packages.map((pkg) => {
                const entry = selection[pkg.id]
                const isChecked = entry?.checked == true
                const savedRecord = assignedMap.get(pkg.id)
                const pkgHints = secretHintsById[pkg.id] || {}

                return (
                  <div
                    key={pkg.id}
                    style={{
                      border:
                        isChecked == true
                          ? "1.5px solid var(--brand, #0756cf)"
                          : "1px solid var(--border-color, #e5e7eb)",
                      borderRadius: "12px",
                      padding: "14px 16px",
                      background:
                        isChecked == true
                          ? "rgba(7, 86, 207, 0.04)"
                          : "var(--surface, #ffffff)",
                      transition: "border-color 0.15s ease, background 0.15s ease",
                    }}
                  >
                    <div
                      style={{
                        display: "flex",
                        alignItems: "flex-start",
                        justifyContent: "space-between",
                        gap: "12px",
                        flexWrap: "wrap",
                      }}
                    >
                      <label
                        style={{
                          display: "flex",
                          alignItems: "flex-start",
                          gap: "12px",
                          cursor: saving == true ? "not-allowed" : "pointer",
                          flex: "1 1 280px",
                        }}
                      >
                        <input
                          type="checkbox"
                          checked={isChecked}
                          disabled={saving == true}
                          onChange={() => togglePackage(pkg)}
                          style={{
                            width: "18px",
                            height: "18px",
                            marginTop: "2px",
                            accentColor: "var(--brand, #0756cf)",
                            cursor: saving == true ? "not-allowed" : "pointer",
                          }}
                        />
                        <div>
                          <div
                            style={{
                              display: "flex",
                              alignItems: "center",
                              gap: "8px",
                              flexWrap: "wrap",
                            }}
                          >
                            <strong style={{ fontSize: "14.5px" }}>{pkg.name}</strong>
                            <code
                              style={{
                                fontSize: "11px",
                                padding: "2px 6px",
                                borderRadius: "6px",
                                background: "rgba(15, 23, 42, 0.06)",
                                color: "#475569",
                              }}
                            >
                              {pkg.code}
                            </code>
                          </div>
                          {Boolean(pkg.description) == true && (
                            <p
                              className="muted small"
                              style={{ marginTop: "4px", marginBottom: "6px" }}
                            >
                              {pkg.description}
                            </p>
                          )}
                          {Array.isArray(pkg.features) == true && pkg.features.length > 0 && (
                            <div
                              style={{
                                display: "flex",
                                flexWrap: "wrap",
                                gap: "6px",
                                marginTop: "4px",
                              }}
                            >
                              {pkg.features.map((feat) => (
                                <span
                                  key={feat}
                                  style={{
                                    fontSize: "11px",
                                    fontWeight: 600,
                                    padding: "2px 8px",
                                    borderRadius: "999px",
                                    background:
                                      isChecked == true
                                        ? "rgba(7, 86, 207, 0.12)"
                                        : "rgba(100, 116, 139, 0.12)",
                                    color: isChecked == true ? "#0756cf" : "#475569",
                                  }}
                                >
                                  özellik: {feat}
                                </span>
                              ))}
                            </div>
                          )}
                          {savedRecord?.assignedAt && (
                            <p className="muted small" style={{ marginTop: "6px" }}>
                              Tanımlanma: {date(savedRecord.assignedAt)}
                            </p>
                          )}
                        </div>
                      </label>

                      <div>
                        <Badge active={isChecked == true && hasActiveSubscription == true}>
                          {isChecked == false
                            ? "Kapalı"
                            : hasActiveSubscription == false
                              ? "Abonelik süresi doldu"
                              : "Aktif"}
                        </Badge>
                      </div>
                    </div>

                    {/* Paket seçiliyse dinamik ayar alanlarını (örn. Groq API Key, Model) otomatik göster */}
                    {isChecked == true && (
                      <PackageConfigFields
                        pkg={pkg}
                        values={entry?.config || {}}
                        secretHints={pkgHints}
                        disabled={saving == true}
                        onChange={(nextCfg) => updateConfig(pkg.id, nextCfg)}
                        idPrefix="pm"
                      />
                    )}
                  </div>
                )
              })}
            </div>
          )}

          {Boolean(error) == true && (
            <p className="error" style={{ marginTop: "10px" }}>
              {error}
            </p>
          )}
        </div>

        <div className="modal-actions">
          <Button
            type="button"
            disabled={saving == true || dirty == false}
            onClick={() => {
              setSelection(buildInitialSelection(business, packages))
              setError("")
            }}
          >
            Vazgeç
          </Button>
          <Button
            kind="primary"
            type="submit"
            disabled={saving == true || dirty == false}
          >
            {saving == true ? "Kaydediliyor…" : "Paketleri kaydet"}
          </Button>
        </div>
      </form>
    </section>
  )
}
