import React, { useState } from "react"
import { Icon, Button, EmailField, ErrorMessage } from "../components"
import { adminLogin } from "../../../services/auth"
export default function Admin({ onSuccess }) {
  const [email, setEmail] = useState(""),
    [password, setPassword] = useState(""),
    [visible, setVisible] = useState(false),
    [busy, setBusy] = useState(false),
    [error, setError] = useState("")
  return (
    <section className="form-view">
      <h1>Platform yöneticisi girişi</h1>
      <p className="intro">Okut Ye yönetici hesabınızla oturum açın.</p>
      <form
        onSubmit={async (e) => {
          e.preventDefault()
          if (busy) return
          setBusy(true)
          setError("")
          try {
            const session = await adminLogin(email, password)
            onSuccess(session)
          } catch (err) {
            if (err.status === 400 || err.status === 401) {
              setPassword("")
              setVisible(false)
            }
            setError(err.message)
          } finally {
            setBusy(false)
          }
        }}
      >
        <fieldset disabled={busy}>
          <EmailField value={email} onChange={setEmail} autoComplete="username" />
          <div className="field">
            <label htmlFor="admin-password">Şifre</label>
            <span className="input-wrap">
              <Icon name="lock" />
              <input
                id="admin-password"
                name="password"
                type={visible ? "text" : "password"}
                autoComplete="current-password"
                value={password}
                onChange={(e) => setPassword(e.target.value)}
                placeholder="Şifrenizi girin"
                required
              />
              <button
                type="button"
                className="eye-button"
                aria-label={visible ? "Şifreyi gizle" : "Şifreyi göster"}
                aria-controls="admin-password"
                onClick={() => setVisible(!visible)}
              >
                <Icon name="eye" />
              </button>
            </span>
          </div>
        </fieldset>
        <ErrorMessage message={error} />
        <Button type="submit" busy={busy}>
          Giriş yap <Icon name="arrow" size={18} />
        </Button>
      </form>
    </section>
  )
}
