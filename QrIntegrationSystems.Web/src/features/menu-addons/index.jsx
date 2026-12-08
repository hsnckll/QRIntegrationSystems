import React from "react"
import ChatbotAddon from "./ChatbotAddon"

// Modüler menü eklenti kaydı (Feature code -> React bileşeni).
// İleride yeni bir paket/özellik eklendiğinde yalnızca buraya yeni eşleme eklenir.
const ADDON_REGISTRY = {
  chatbot: ChatbotAddon,
}

export default function MenuAddons({
  features = [],
  slug = "",
  businessName = "Menü",
  categories = [],
  embedded = false,
}) {
  if (Array.isArray(features) == false || features.length === 0) {
    return null
  }

  const normalized = features
    .map((code) => String(code || "").trim().toLowerCase())
    .filter((code, idx, arr) => Boolean(code) == true && arr.indexOf(code) === idx)

  return (
    <>
      {normalized.map((code) => {
        const AddonComponent = ADDON_REGISTRY[code]
        if (AddonComponent == null) {
          return null
        }
        return (
          <AddonComponent
            key={code}
            slug={slug}
            businessName={businessName}
            categories={categories}
            embedded={embedded}
          />
        )
      })}
    </>
  )
}
