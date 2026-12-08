import React, { useEffect, useRef, useState } from "react"
import tablePhoto from "../../assets/branding/okut-ye-login-table.jpg"
import PlatformBrand from "../../shared/PlatformBrand"
import { completeLogin, readSession, landingFor, isAdminPath } from "../../shared/session"
import Admin from "./pages/Admin"
import Business from "./pages/Business"

const isAdminRoute = () => isAdminPath(location.pathname, location.hash)

export default function Login() {
  const [isAdmin, setIsAdmin] = useState(isAdminRoute)
  const mainRef = useRef(null)

  useEffect(() => {
    const redirect = () => {
      const session = readSession()
      if (session) location.replace(landingFor(session.role))
    }
    redirect()
    window.addEventListener("pageshow", redirect)
    return () => window.removeEventListener("pageshow", redirect)
  }, [])

  useEffect(() => {
    const updateRoute = () => setIsAdmin(isAdminRoute())
    window.addEventListener("hashchange", updateRoute)
    window.addEventListener("popstate", updateRoute)
    return () => {
      window.removeEventListener("hashchange", updateRoute)
      window.removeEventListener("popstate", updateRoute)
    }
  }, [])

  useEffect(() => {
    document.title = `${isAdmin ? "Platform yöneticisi girişi" : "İşletme paneline giriş"} · Okut Ye`
    mainRef.current?.focus({ preventScroll: true })
  }, [isAdmin])

  if (readSession()) return <p role="status">Panelinize yönlendiriliyor…</p>

  return (
    <div className="auth-app">
      {isAdmin ? (
        <div className="auth-admin-art" aria-hidden="true">
          <div className="auth-admin-mark">
            <span /><span /><span /><span />
            <div className="auth-admin-modules"><span /><span /><span /><span /></div>
          </div>
        </div>
      ) : (
        <div className="auth-scene" aria-hidden="true" style={{ "--auth-scene-image": `url("${tablePhoto}")` }} />
      )}
      <header className="auth-brand">
        <PlatformBrand subtitle="menü cebinde, afiyet masanda" />
      </header>
      <main className="auth-main" ref={mainRef} tabIndex={-1}>
        {isAdmin ? <Admin onSuccess={completeLogin} /> : <Business onSuccess={completeLogin} />}
      </main>
      <footer className="auth-footer">© {new Date().getFullYear()} Okut Ye</footer>
    </div>
  )
}
