import React, { useEffect, useRef, useState } from "react"
import { Icon, Button, EmailField, ErrorMessage } from "../components"
import { sendOtp, verifyOtp } from "../../../services/auth"

export default function Business({ onSuccess }) {
  const [email, setEmail] = useState("")
  const [sentEmail, setSentEmail] = useState("")
  const [step, setStep] = useState("email")
  const [code, setCode] = useState("")
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState("")
  const [info, setInfo] = useState(() =>
    new URLSearchParams(location.search).get("emailUpdated") === "1"
      ? "E-posta adresiniz güncellendi. Yeni e-posta adresinizle yeniden giriş yapın."
      : "",
  )
  const [challenge, setChallenge] = useState(null)
  const [now, setNow] = useState(Date.now)
  const codeRef = useRef(null)
  const emailRef = useRef(null)

  const isCodeStep = step === "otp"
  const lockoutUntil = parseInt(localStorage.getItem("ip_lock_until") || "0", 10)
  const isLocked = lockoutUntil > now

  useEffect(() => {
    const id = setInterval(() => setNow(Date.now()), 1000)
    return () => clearInterval(id)
  }, [])

  useEffect(() => {
    if (isLocked) {
      if (isCodeStep) setStep("email")
      return
    }
    if (isCodeStep) codeRef.current?.focus()
    else if (challenge) emailRef.current?.focus()
  }, [isCodeStep, challenge, isLocked])

  function handleAuthError(err) {
    if (err.status === 429 || err.details?.code === "IP_LOCKED") {
      const retryAfter = err.details?.retryAfterSeconds || 300
      const lockedAt = Date.now()
      localStorage.setItem("ip_lock_until", String(lockedAt + retryAfter * 1000))
      setNow(lockedAt)
      setStep("email")
    } else {
      setError(err.message)
    }
  }

  async function requestCode(resend = false) {
    if (busy || isLocked) return
    setBusy(true)
    setError("")
    setInfo("")
    try {
      const address = resend ? sentEmail : email.trim().toLowerCase()
      const result = await sendOtp(address)
      setSentEmail(address)
      setChallenge(result)
      setNow(Date.now())
      setCode("")
      setStep("otp")
      if (resend) setInfo(result.message)
    } catch (err) {
      handleAuthError(err)
    } finally {
      setBusy(false)
    }
  }

  async function submitCode(event) {
    event.preventDefault()
    if (busy || isLocked || expires === 0) return
    setBusy(true)
    setError("")
    setInfo("")
    try {
      onSuccess(await verifyOtp(sentEmail, code))
    } catch (err) {
      handleAuthError(err)
    } finally {
      setBusy(false)
    }
  }

  const remaining = Math.max(0, Math.ceil(((challenge?.resendAt || 0) - now) / 1000))
  const expires = Math.max(0, Math.ceil(((challenge?.expiresAt || 0) - now) / 1000))
  const lockRemaining = Math.max(0, Math.ceil((lockoutUntil - now) / 1000))

  return (
    <section className="form-view">
      <h1>{isCodeStep ? "E-postanızı doğrulayın" : "İşletme paneline giriş"}</h1>
      {isCodeStep ? (
        <>
          <p className="intro destination" id="code-destination">
            Kodun gönderildiği adres: <strong>{sentEmail}</strong>
          </p>
          <button
            className="text-action change-email"
            type="button"
            disabled={busy}
            onClick={() => {
              setStep("email")
              setError("")
              setInfo("")
            }}
          >
            E-postayı değiştir
          </button>
          <form onSubmit={submitCode}>
            <label className="field">
              <span>Doğrulama kodu</span>
              <input
                ref={codeRef}
                className="otp-input"
                name="code"
                aria-describedby="code-destination otp-help"
                type="text"
                inputMode="numeric"
                autoComplete="one-time-code"
                pattern="[0-9]{6}"
                minLength={6}
                maxLength={6}
                required
                value={code}
                disabled={busy}
                onChange={(event) => setCode(event.target.value.replace(/\D/g, "").slice(0, 6))}
              />
            </label>
            <p className="code-timing" id="otp-help">
              {expires
                ? `6 haneli kod · Kalan süre: ${Math.floor(expires / 60)}:${String(expires % 60).padStart(2, "0")}`
                : "Kodun süresi doldu. Yeni bir kod isteyin."}
            </p>
            <ErrorMessage message={error} />
            {info && <p className="status" role="status">{info}</p>}
            <Button type="submit" busy={busy} disabled={code.length !== 6 || expires === 0}>
              Doğrula ve devam et <Icon name="arrow" size={18} />
            </Button>
            <p className="code-help">Kod gelmediyse gelen kutunuzu ve spam klasörünü kontrol edin.</p>
            <button
              className="text-action"
              type="button"
              disabled={remaining > 0 || busy}
              onClick={() => requestCode(true)}
            >
              {remaining > 0 ? `Kodu yeniden gönder (${remaining} sn)` : "Kodu yeniden gönder"}
            </button>
          </form>
        </>
      ) : (
        <>
          <p className="intro">İşletmenizin kayıtlı e-posta adresini girin.</p>
          <form onSubmit={(event) => {
            event.preventDefault()
            requestCode()
          }}>
            <EmailField inputRef={emailRef} value={email} onChange={setEmail} disabled={busy || isLocked} />
            {info && <p className="status" role="status">{info}</p>}
            {isLocked ? (
              <div className="error">
                <Icon name="shield" size={18} />
                <div>
                  <strong role="alert">Çok fazla deneme yapıldı. Tekrar denemeden önce bekleyin.</strong>
                  <p role="timer">Kalan süre: {Math.floor(lockRemaining / 60)}:{String(lockRemaining % 60).padStart(2, "0")}</p>
                </div>
              </div>
            ) : (
              <>
                <ErrorMessage message={error} />
                <Button type="submit" busy={busy}>
                  Kod gönder <Icon name="arrow" size={18} />
                </Button>
              </>
            )}
          </form>
        </>
      )}
    </section>
  )
}
