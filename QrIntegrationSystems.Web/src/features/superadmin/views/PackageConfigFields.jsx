import React, { useState } from "react"

// Bir paketin ConfigSchema tanımına göre dinamik ayar alanlarını çizer.
// İleride yeni bir paket ve şema eklendiğinde hiçbir frontend kodu değiştirmeden burada otomatik görünür.
export default function PackageConfigFields({
  pkg,
  values = {},
  secretHints = {},
  disabled = false,
  onChange,
  idPrefix = "pkg",
}) {
  const [revealed, setRevealed] = useState({})
  const schema = Array.isArray(pkg?.configSchema) == true ? pkg.configSchema : []

  if (schema.length === 0) {
    return null
  }

  function updateField(key, nextValue) {
    onChange({
      ...values,
      [key]: nextValue,
    })
  }

  return (
    <div
      style={{
        marginTop: "12px",
        paddingTop: "12px",
        borderTop: "1px dashed var(--border-color, #cbd5e1)",
        paddingLeft: "28px",
        display: "grid",
        gap: "10px",
      }}
    >
      {schema.map((field) => {
        const inputId = `${idPrefix}-${pkg.id}-${field.key}`
        const isSecret = field.type === "secret"
        const isSelect = field.type === "select"
        const hint = isSecret == true ? secretHints?.[field.key] || "" : ""
        const hasSavedSecret = Boolean(hint) == true
        const currentValue =
          values[field.key] !== undefined
            ? values[field.key]
            : isSecret == true
              ? ""
              : field.defaultValue || ""
        const isShown = revealed[field.key] == true

        return (
          <div key={field.key} style={{ display: "grid", gap: "4px" }}>
            <div
              style={{
                display: "flex",
                alignItems: "center",
                justifyContent: "space-between",
                gap: "8px",
                flexWrap: "wrap",
              }}
            >
              <label
                htmlFor={inputId}
                style={{ fontSize: "12.5px", fontWeight: 600, color: "#1e293b" }}
              >
                {field.label}
                {field.required == true && hasSavedSecret == false && (
                  <span style={{ color: "#dc2626", marginLeft: "3px" }}>*</span>
                )}
              </label>
              {hasSavedSecret == true && (
                <span
                  style={{
                    fontSize: "11px",
                    fontWeight: 600,
                    padding: "2px 8px",
                    borderRadius: "999px",
                    background: "rgba(16, 185, 129, 0.12)",
                    color: "#047857",
                  }}
                >
                  Kayıtlı: {hint}
                </span>
              )}
            </div>

            {isSelect == true ? (
              <select
                id={inputId}
                disabled={disabled == true}
                value={currentValue}
                onChange={(e) => updateField(field.key, e.target.value)}
                style={{
                  width: "100%",
                  padding: "8px 10px",
                  borderRadius: "8px",
                  border: "1px solid var(--border-color, #cbd5e1)",
                  background: "#ffffff",
                  fontSize: "13px",
                }}
              >
                {(field.options || []).map((opt) => (
                  <option key={opt.value} value={opt.value}>
                    {opt.label}
                  </option>
                ))}
              </select>
            ) : isSecret == true ? (
              <div style={{ display: "flex", gap: "6px", alignItems: "center" }}>
                <input
                  id={inputId}
                  type={isShown == true ? "text" : "password"}
                  autoComplete="new-password"
                  spellCheck={false}
                  disabled={disabled == true}
                  required={field.required == true && hasSavedSecret == false}
                  value={currentValue}
                  placeholder={
                    hasSavedSecret == true
                      ? "Mevcut anahtarı korumak için boş bırakın; değiştirmek için yenisini girin"
                      : field.placeholder || "Anahtarı girin"
                  }
                  onChange={(e) => updateField(field.key, e.target.value)}
                  style={{
                    flex: 1,
                    padding: "8px 10px",
                    borderRadius: "8px",
                    border: "1px solid var(--border-color, #cbd5e1)",
                    background: "#ffffff",
                    fontSize: "13px",
                    fontFamily: "ui-monospace, SFMono-Regular, Menlo, Consolas, monospace",
                  }}
                />
                <button
                  type="button"
                  className="button"
                  disabled={disabled == true}
                  onClick={() =>
                    setRevealed((prev) => ({
                      ...prev,
                      [field.key]: prev[field.key] == true ? false : true,
                    }))
                  }
                  style={{ padding: "7px 10px", fontSize: "12px", whiteSpace: "nowrap" }}
                >
                  {isShown == true ? "Gizle" : "Göster"}
                </button>
              </div>
            ) : (
              <input
                id={inputId}
                type={field.type === "url" ? "url" : field.type === "number" ? "number" : "text"}
                disabled={disabled == true}
                required={field.required == true}
                value={currentValue}
                placeholder={field.placeholder || ""}
                onChange={(e) => updateField(field.key, e.target.value)}
                style={{
                  width: "100%",
                  padding: "8px 10px",
                  borderRadius: "8px",
                  border: "1px solid var(--border-color, #cbd5e1)",
                  background: "#ffffff",
                  fontSize: "13px",
                }}
              />
            )}

            {Boolean(field.helpText) == true && (
              <small className="muted" style={{ fontSize: "11.5px", lineHeight: 1.35 }}>
                {field.helpText}
              </small>
            )}
          </div>
        )
      })}
    </div>
  )
}

export function validatePackageConfigs(packages, selectionsById, savedSecretHintsById = {}) {
  for (const pkg of packages || []) {
    const entry = selectionsById[pkg.id]
    if (entry?.checked !== true) {
      continue
    }
    const schema = Array.isArray(pkg.configSchema) == true ? pkg.configSchema : []
    const values = entry.config || {}
    const hints = savedSecretHintsById[pkg.id] || {}

    for (const field of schema) {
      if (field.required !== true) {
        continue
      }
      const typed = String(values[field.key] ?? "").trim()
      const hasSaved = field.type === "secret" && Boolean(hints[field.key]) == true
      if (Boolean(typed) == false && hasSaved == false) {
        return `${pkg.name} için "${field.label}" alanı zorunludur.`
      }
    }
  }
  return ""
}
