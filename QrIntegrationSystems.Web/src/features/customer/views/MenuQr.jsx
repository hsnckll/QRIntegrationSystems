import { useEffect, useState } from "react"
import { Button, Icon } from "../../../shared/components"
import "./menu-qr.css"

export default function MenuQr({ business }) {
  const { name, slug, qrImage, qrTargetUrl } = business
  const [attempt, setAttempt] = useState(0)
  const [imageUrl, setImageUrl] = useState("")
  const [status, setStatus] = useState("loading")

  useEffect(() => {
    if (!qrImage && !qrTargetUrl) return

    const controller = new AbortController()
    const timeout = setTimeout(() => controller.abort(), 15000)
    let disposed = false
    let previewUrl

    async function loadOriginal() {
      try {
        if (!qrImage) return ""
        const response = await fetch(qrImage, {
          signal: controller.signal,
          cache: attempt ? "reload" : "default",
        })
        if (!response.ok) return ""
        const png = await response.blob()
        if (png.type !== "image/png" || !png.size || disposed) return ""
        const bitmap = await createImageBitmap(png)
        bitmap.close()
        if (disposed) return ""
        previewUrl = URL.createObjectURL(png)
        return previewUrl
      } catch {
        return ""
      } finally {
        clearTimeout(timeout)
      }
    }

    async function loadQr() {
      const original = await loadOriginal()
      if (disposed) return
      if (original) {
        setImageUrl(original)
        return
      }

      try {
        const target = new URL(qrTargetUrl)
        if (!["http:", "https:"].includes(target.protocol)) throw new Error("Invalid QR target")
        const { default: QRCode } = await import("qrcode")
        const png = await QRCode.toDataURL(qrTargetUrl, { width: 768, margin: 4, errorCorrectionLevel: "Q" })
        if (!disposed) setImageUrl(png)
      } catch {
        if (!disposed) setStatus("error")
      }
    }

    loadQr()
    return () => {
      disposed = true
      clearTimeout(timeout)
      controller.abort()
      if (previewUrl) URL.revokeObjectURL(previewUrl)
    }
  }, [qrImage, qrTargetUrl, attempt])

  function retry() {
    setImageUrl("")
    setStatus("loading")
    setAttempt(attempt + 1)
  }

  if (!qrImage && !qrTargetUrl) {
    return (
      <section className="surface menu-qr-empty">
        <h2>Henüz aktif bir QR kodunuz yok</h2>
        <p className="muted">QR kodunuz işletmenize tanımlandığında burada görünecek.</p>
      </section>
    )
  }

  return (
    <section className="surface menu-qr" aria-label="Menü QR kodu">
      <div className="menu-qr-preview" aria-busy={status === "loading"}>
        {imageUrl && status !== "error" && (
          <img
            className={status === "ready" ? "" : "menu-qr-pending"}
            src={imageUrl}
            alt={`${name} menüsünün QR kodu`}
            width="224"
            height="224"
            onLoad={() => setStatus("ready")}
            onError={() => setStatus("error")}
          />
        )}
        {status === "loading" && <span className="menu-qr-placeholder" aria-hidden="true" />}
        {status === "error" && <Icon name="qr" size={40} />}
      </div>
      <div className="menu-qr-details">
        <h2>{name}</h2>
        {status === "loading" && <p className="muted" role="status">QR kodu yükleniyor…</p>}
        {status === "ready" && (
          <a className="button primary" href={imageUrl} download={`${slug || "menu"}-qr.png`}>
            <Icon name="download" size={18} />
            PNG indir
          </a>
        )}
        {status === "error" && (
          <>
            <p className="muted" role="alert">QR kodu yüklenemedi.</p>
            <Button onClick={retry}>Tekrar dene</Button>
          </>
        )}
      </div>
    </section>
  )
}
