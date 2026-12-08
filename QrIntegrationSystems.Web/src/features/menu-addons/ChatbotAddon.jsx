import React, { useEffect, useMemo, useRef, useState } from "react"
import { menuApi } from "../../services/api/endpoints"
import { getSubdomainSlug } from "../../shared/session"

// Okut Ye resmi marka renk paleti (branding.css & dashboard.css ile birebir uyumlu)
const BRAND = {
  blue: "#0756cf",
  blueHover: "#0647ab",
  blueSoft: "#edf2ff",
  blueBorder: "#c8d7fa",
  navy: "#14243f",
  ink: "#202c42",
  muted: "#69758a",
  gold: "#dda52c",
  goldSoft: "#fff5dc",
  goldInk: "#684705",
  surface: "#ffffff",
  bg: "#f6f8fb",
  line: "#e8edf4",
  lineStrong: "#dfe5ef",
  live: "#2c9467",
}

const priceFormat = new Intl.NumberFormat("tr-TR", {
  style: "currency",
  currency: "TRY",
  maximumFractionDigits: 2,
})

function buildWelcomeMessage(businessName) {
  return {
    id: "welcome",
    role: "assistant",
    content: `Merhaba! ${businessName} menü asistanıyım. Damak tadınıza, tercihinize veya bütçenize göre menüden en uygun ürünleri önerebilirim. Bugün canınız nasıl bir şey çekiyor?`,
    recommendations: [],
  }
}

function buildQuickPrompts(categories) {
  const names = (Array.isArray(categories) == true ? categories : [])
    .map((c) => String(c?.name || "").toLocaleLowerCase("tr"))
    .join(" ")

  const prompts = ["Bugün en çok neyi önerirsin?"]

  if (names.includes("kahve") == true || names.includes("iced") == true || names.includes("espresso") == true) {
    prompts.push("Soğuk veya yumuşak içimli bir kahve önerir misin?")
  } else if (names.includes("balık") == true || names.includes("deniz") == true || names.includes("meze") == true) {
    prompts.push("Balık ve yanına yakışacak meze önerir misin?")
  } else {
    prompts.push("En doyurucu seçeneğiniz hangisi?")
  }

  if (names.includes("tatlı") == true || names.includes("cheesecake") == true || names.includes("waffle") == true || names.includes("pasta") == true) {
    prompts.push("Tatlı bir şeyler istiyorum, ne önerirsin?")
  } else {
    prompts.push("Hafif bir şeyler ne seçebilirim?")
  }

  if (names.includes("içecek") == true || names.includes("meşrubat") == true || names.includes("frozen") == true || names.includes("çay") == true) {
    prompts.push("Ferahlatıcı bir içecek önerir misin?")
  } else {
    prompts.push("Uygun fiyatlı en iyi seçenekler neler?")
  }

  return prompts.slice(0, 4)
}

export default function ChatbotAddon({
  slug = "",
  businessName = "Menü",
  categories = [],
  embedded = false,
}) {
  const [open, setOpen] = useState(false)
  const [input, setInput] = useState("")
  const [sending, setSending] = useState(false)
  const [messages, setMessages] = useState(() => [buildWelcomeMessage(businessName)])

  const scrollRef = useRef(null)
  const inputRef = useRef(null)

  const resolvedSlug =
    slug ||
    new URLSearchParams(window.location.search).get("slug") ||
    getSubdomainSlug()

  const quickPrompts = useMemo(() => buildQuickPrompts(categories), [categories])

  useEffect(() => {
    setMessages((prev) => {
      if (prev.length === 1 && prev[0].id === "welcome") {
        return [buildWelcomeMessage(businessName)]
      }
      return prev
    })
  }, [businessName])

  useEffect(() => {
    if (open == true && scrollRef.current != null) {
      scrollRef.current.scrollTop = scrollRef.current.scrollHeight
    }
    if (open == true && inputRef.current != null) {
      inputRef.current.focus()
    }
  }, [open, messages, sending])

  useEffect(() => {
    if (open == false) return
    const onKeyDown = (event) => {
      if (event.key === "Escape") {
        setOpen(false)
      }
    }
    window.addEventListener("keydown", onKeyDown)
    return () => window.removeEventListener("keydown", onKeyDown)
  }, [open])

  if (Boolean(resolvedSlug) == false) {
    return null
  }

  function resetChat() {
    if (sending == true) return
    setMessages([buildWelcomeMessage(businessName)])
    setInput("")
    if (inputRef.current != null) {
      inputRef.current.focus()
    }
  }

  async function sendMessage(textToSend) {
    const cleanText = String(textToSend ?? input).trim()
    if (Boolean(cleanText) == false || sending == true) {
      return
    }

    const userMsg = {
      id: "u-" + Date.now(),
      role: "user",
      content: cleanText,
      recommendations: [],
    }

    const historyPayload = messages
      .filter((m) => m.id !== "welcome")
      .slice(-6)
      .map((m) => ({
        role: m.role,
        content: m.content,
      }))

    setMessages((prev) => [...prev, userMsg])
    setInput("")
    setSending(true)

    try {
      const res = await menuApi.chat(resolvedSlug, {
        message: cleanText,
        history: historyPayload,
      })

      setMessages((prev) => [
        ...prev,
        {
          id: "a-" + Date.now(),
          role: "assistant",
          content:
            res?.reply ||
            "Menümüzü inceledim, size damak tadınıza uygun seçenekleri paylaşmaktan mutluluk duyarım.",
          recommendations: Array.isArray(res?.recommendations) == true ? res.recommendations : [],
        },
      ])
    } catch (err) {
      let friendly = err?.message || "Şu anda bağlantı kurulamadı. Lütfen birkaç saniye sonra tekrar deneyin."
      if (err?.status === 403) {
        friendly = "Bu işletme için yapay zeka menü asistanı şu anda aktif değil."
      } else if (err?.status === 429) {
        friendly = "Kısa sürede çok fazla mesaj gönderildi. Lütfen biraz bekleyip tekrar deneyin."
      }
      setMessages((prev) => [
        ...prev,
        {
          id: "e-" + Date.now(),
          role: "assistant",
          content: friendly,
          recommendations: [],
        },
      ])
    } finally {
      setSending(false)
    }
  }

  const positionType = embedded == true ? "absolute" : "fixed"
  const canSend = sending == false && Boolean(input.trim()) == true
  const hasConversation = messages.length > 1

  return (
    <>
      <style>{`
        @keyframes okutyeSheetIn {
          from { transform: translateY(100%); opacity: 0.78; }
          to { transform: translateY(0); opacity: 1; }
        }
        @keyframes okutyeFadeIn {
          from { opacity: 0; }
          to { opacity: 1; }
        }
        @keyframes okutyeDotPulse {
          0%, 80%, 100% { opacity: 0.3; transform: scale(0.84); }
          40% { opacity: 1; transform: scale(1); }
        }
        .okutye-chat-launcher {
          transition: transform 0.16s ease, box-shadow 0.16s ease, border-color 0.16s ease;
        }
        .okutye-chat-launcher:hover {
          transform: translateY(-2px);
          box-shadow: 0 16px 36px rgba(20, 36, 63, 0.34);
          border-color: ${BRAND.gold};
        }
        .okutye-chat-launcher:active {
          transform: translateY(0);
        }
        .okutye-chat-chip {
          transition: background 0.14s ease, border-color 0.14s ease, color 0.14s ease;
        }
        .okutye-chat-chip:hover {
          background: ${BRAND.blueSoft} !important;
          border-color: ${BRAND.blueBorder} !important;
          color: ${BRAND.blue} !important;
        }
        .okutye-chat-input:focus {
          border-color: ${BRAND.blue} !important;
          box-shadow: 0 0 0 3px rgba(7, 86, 207, 0.12) !important;
          background: ${BRAND.surface} !important;
        }
        .okutye-chat-send:hover:not(:disabled) {
          background: ${BRAND.blueHover} !important;
        }
      `}</style>

      {/* Alt Kenar Okut Ye Temalı İnce Tetikleyici Çubuk */}
      {open == false && (
        <div
          style={{
            position: positionType,
            left: 0,
            right: 0,
            bottom: 0,
            zIndex: 9990,
            pointerEvents: "none",
            display: "flex",
            justifyContent: "center",
            padding: "0 12px max(12px, env(safe-area-inset-bottom)) 12px",
            fontFamily: "Manrope, 'Segoe UI', -apple-system, BlinkMacSystemFont, sans-serif",
          }}
        >
          <button
            type="button"
            className="okutye-chat-launcher"
            onClick={() => setOpen(true)}
            aria-label="Okut Ye Yapay Zeka Menü Asistanını Aç"
            style={{
              pointerEvents: "auto",
              width: "min(460px, 100%)",
              display: "flex",
              alignItems: "center",
              justifyContent: "space-between",
              gap: "12px",
              padding: "9px 12px 9px 10px",
              borderRadius: "999px",
              border: `1.5px solid rgba(221, 165, 44, 0.72)`,
              background: `linear-gradient(135deg, ${BRAND.navy} 0%, #1c3560 100%)`,
              color: "#ffffff",
              boxShadow: "0 12px 30px rgba(20, 36, 63, 0.28)",
              cursor: "pointer",
              textAlign: "left",
            }}
          >
            <span style={{ display: "inline-flex", alignItems: "center", gap: "10px", minWidth: 0 }}>
              <span
                aria-hidden="true"
                style={{
                  width: "30px",
                  height: "30px",
                  borderRadius: "999px",
                  background: BRAND.blue,
                  border: `1.5px solid ${BRAND.gold}`,
                  display: "grid",
                  placeItems: "center",
                  fontSize: "13px",
                  color: BRAND.goldSoft,
                  flexShrink: 0,
                }}
              >
                ✦
              </span>
              <span
                style={{
                  fontSize: "13.5px",
                  fontWeight: 700,
                  letterSpacing: "-0.1px",
                  whiteSpace: "nowrap",
                  overflow: "hidden",
                  textOverflow: "ellipsis",
                }}
              >
                Menü asistanına sor — ne seçsem?
              </span>
            </span>
            <span
              style={{
                fontSize: "11px",
                fontWeight: 800,
                letterSpacing: "0.02em",
                padding: "4px 10px",
                borderRadius: "999px",
                background: BRAND.goldSoft,
                color: BRAND.goldInk,
                flexShrink: 0,
              }}
            >
              Okut Ye AI
            </span>
          </button>
        </div>
      )}

      {/* Alttan Açılan Modern Çekmece (Bottom Sheet — Okut Ye Marka Kimliği) */}
      {open == true && (
        <div
          role="dialog"
          aria-modal="true"
          aria-label="Yapay Zeka Menü Asistanı"
          style={{
            position: positionType,
            inset: 0,
            zIndex: 9999,
            display: "flex",
            flexDirection: "column",
            justifyContent: "flex-end",
            alignItems: "center",
            background: "rgba(20, 36, 63, 0.52)",
            backdropFilter: "blur(3px)",
            WebkitBackdropFilter: "blur(3px)",
            animation: "okutyeFadeIn 0.16s ease-out",
            fontFamily: "Manrope, 'Segoe UI', -apple-system, BlinkMacSystemFont, sans-serif",
          }}
          onClick={(e) => {
            if (e.target === e.currentTarget) {
              setOpen(false)
            }
          }}
        >
          <section
            style={{
              width: "min(560px, 100%)",
              height: embedded == true ? "min(84%, 530px)" : "min(80dvh, 640px)",
              background: BRAND.bg,
              color: BRAND.ink,
              borderRadius: "22px 22px 0 0",
              boxShadow: "0 -18px 50px rgba(20, 36, 63, 0.34)",
              display: "flex",
              flexDirection: "column",
              overflow: "hidden",
              animation: "okutyeSheetIn 0.22s cubic-bezier(0.22, 1, 0.36, 1)",
            }}
          >
            {/* Üst Marka Başlığı (Okut Ye Lacivert → Mavi + Altın Vurgu Çizgisi) */}
            <div
              style={{
                background: `linear-gradient(135deg, ${BRAND.navy} 0%, ${BRAND.blue} 100%)`,
                borderBottom: `2.5px solid ${BRAND.gold}`,
                color: "#ffffff",
              }}
            >
              {/* Tutamaç Çubuğu */}
              <div
                onClick={() => setOpen(false)}
                style={{
                  display: "flex",
                  justifyContent: "center",
                  padding: "8px 0 3px",
                  cursor: "pointer",
                }}
              >
                <span
                  style={{
                    width: "40px",
                    height: "4px",
                    borderRadius: "999px",
                    background: "rgba(255, 255, 255, 0.34)",
                  }}
                />
              </div>

              <header
                style={{
                  padding: "4px 16px 12px",
                  display: "flex",
                  alignItems: "center",
                  justifyContent: "space-between",
                  gap: "10px",
                }}
              >
                <div style={{ display: "flex", alignItems: "center", gap: "10px", minWidth: 0 }}>
                  <div
                    aria-hidden="true"
                    style={{
                      width: "36px",
                      height: "36px",
                      borderRadius: "11px",
                      background: "rgba(255, 255, 255, 0.14)",
                      border: `1.5px solid ${BRAND.gold}`,
                      display: "grid",
                      placeItems: "center",
                      fontSize: "15px",
                      color: BRAND.goldSoft,
                      flexShrink: 0,
                    }}
                  >
                    ✦
                  </div>
                  <div style={{ minWidth: 0 }}>
                    <strong
                      style={{
                        display: "block",
                        fontSize: "14.5px",
                        fontWeight: 700,
                        color: "#ffffff",
                        letterSpacing: "-0.2px",
                        whiteSpace: "nowrap",
                        overflow: "hidden",
                        textOverflow: "ellipsis",
                      }}
                    >
                      {businessName}
                    </strong>
                    <span
                      style={{
                        fontSize: "11.5px",
                        color: "rgba(255, 255, 255, 0.86)",
                        display: "inline-flex",
                        alignItems: "center",
                        gap: "6px",
                      }}
                    >
                      <span
                        style={{
                          width: "7px",
                          height: "7px",
                          borderRadius: "50%",
                          background: "#4ade80",
                          display: "inline-block",
                        }}
                      />
                      Okut Ye · Yapay Zeka Menü Asistanı
                    </span>
                  </div>
                </div>

                <div style={{ display: "inline-flex", alignItems: "center", gap: "6px", flexShrink: 0 }}>
                  {hasConversation == true && (
                    <button
                      type="button"
                      onClick={resetChat}
                      disabled={sending == true}
                      title="Sohbeti temizle"
                      style={{
                        padding: "6px 10px",
                        borderRadius: "999px",
                        border: "1px solid rgba(255, 255, 255, 0.28)",
                        background: "rgba(255, 255, 255, 0.12)",
                        color: "#ffffff",
                        fontSize: "11.5px",
                        fontWeight: 600,
                        cursor: sending == true ? "not-allowed" : "pointer",
                      }}
                    >
                      Temizle
                    </button>
                  )}
                  <button
                    type="button"
                    onClick={() => setOpen(false)}
                    aria-label="Asistanı kapat"
                    style={{
                      width: "32px",
                      height: "32px",
                      borderRadius: "999px",
                      border: "1px solid rgba(255, 255, 255, 0.28)",
                      background: "rgba(20, 36, 63, 0.35)",
                      color: "#ffffff",
                      fontSize: "18px",
                      lineHeight: 1,
                      cursor: "pointer",
                      display: "grid",
                      placeItems: "center",
                    }}
                  >
                    ×
                  </button>
                </div>
              </header>
            </div>

            {/* Mesaj Akışı */}
            <div
              ref={scrollRef}
              style={{
                flex: 1,
                overflowY: "auto",
                padding: "16px",
                display: "flex",
                flexDirection: "column",
                gap: "12px",
                background: BRAND.bg,
              }}
            >
              {messages.map((msg) => {
                const isUser = msg.role === "user"
                return (
                  <div
                    key={msg.id}
                    style={{
                      alignSelf: isUser == true ? "flex-end" : "flex-start",
                      maxWidth: "89%",
                      display: "flex",
                      flexDirection: "column",
                      gap: "8px",
                    }}
                  >
                    <div
                      style={{
                        background: isUser == true ? BRAND.blue : BRAND.surface,
                        color: isUser == true ? "#ffffff" : BRAND.ink,
                        padding: "11px 14px",
                        borderRadius:
                          isUser == true
                            ? "16px 16px 4px 16px"
                            : "16px 16px 16px 4px",
                        fontSize: "13.5px",
                        fontWeight: isUser == true ? 500 : 400,
                        lineHeight: 1.52,
                        border:
                          isUser == true ? "none" : `1px solid ${BRAND.line}`,
                        boxShadow:
                          isUser == true
                            ? "0 4px 12px rgba(7, 86, 207, 0.2)"
                            : "0 2px 8px rgba(20, 36, 63, 0.05)",
                        whiteSpace: "pre-wrap",
                      }}
                    >
                      {msg.content}
                    </div>

                    {Array.isArray(msg.recommendations) == true &&
                      msg.recommendations.length > 0 && (
                        <div style={{ display: "flex", flexDirection: "column", gap: "7px" }}>
                          {msg.recommendations.map((rec) => (
                            <div
                              key={rec.productId}
                              style={{
                                background: BRAND.surface,
                                border: `1px solid ${BRAND.lineStrong}`,
                                borderLeft: `3.5px solid ${BRAND.gold}`,
                                borderRadius: "12px",
                                padding: "10px 12px",
                                display: "flex",
                                alignItems: "center",
                                justifyContent: "space-between",
                                gap: "12px",
                                boxShadow: "0 2px 8px rgba(20, 36, 63, 0.05)",
                              }}
                            >
                              <div style={{ minWidth: 0 }}>
                                <span
                                  style={{
                                    display: "inline-block",
                                    fontSize: "10px",
                                    fontWeight: 700,
                                    textTransform: "uppercase",
                                    letterSpacing: "0.04em",
                                    color: BRAND.goldInk,
                                    background: BRAND.goldSoft,
                                    padding: "1.5px 7px",
                                    borderRadius: "999px",
                                    marginBottom: "4px",
                                  }}
                                >
                                  {rec.categoryName}
                                </span>
                                <strong
                                  style={{
                                    display: "block",
                                    fontSize: "13.5px",
                                    fontWeight: 700,
                                    color: BRAND.navy,
                                    lineHeight: 1.3,
                                  }}
                                >
                                  {rec.name}
                                </strong>
                                {Boolean(rec.description) == true && (
                                  <small
                                    style={{
                                      display: "block",
                                      fontSize: "11.5px",
                                      color: BRAND.muted,
                                      marginTop: "3px",
                                      lineHeight: 1.4,
                                    }}
                                  >
                                    {rec.description}
                                  </small>
                                )}
                              </div>
                              <span
                                style={{
                                  background: BRAND.blueSoft,
                                  color: BRAND.blue,
                                  border: `1px solid ${BRAND.blueBorder}`,
                                  padding: "6px 10px",
                                  borderRadius: "9px",
                                  fontSize: "12.5px",
                                  fontWeight: 800,
                                  fontVariantNumeric: "tabular-nums",
                                  whiteSpace: "nowrap",
                                  flexShrink: 0,
                                }}
                              >
                                {priceFormat.format(rec.price)}
                              </span>
                            </div>
                          ))}
                        </div>
                      )}
                  </div>
                )
              })}

              {/* Dinamik Hazır Soru Önerileri */}
              {messages.length <= 2 && sending == false && (
                <div
                  style={{
                    display: "flex",
                    flexWrap: "wrap",
                    gap: "7px",
                    marginTop: "2px",
                  }}
                >
                  {quickPrompts.map((prompt) => (
                    <button
                      key={prompt}
                      type="button"
                      className="okutye-chat-chip"
                      onClick={() => sendMessage(prompt)}
                      style={{
                        background: BRAND.surface,
                        color: BRAND.navy,
                        border: `1px solid ${BRAND.lineStrong}`,
                        borderRadius: "999px",
                        padding: "7px 13px",
                        fontSize: "12px",
                        fontWeight: 600,
                        cursor: "pointer",
                        textAlign: "left",
                        boxShadow: "0 1px 4px rgba(20, 36, 63, 0.04)",
                      }}
                    >
                      {prompt}
                    </button>
                  ))}
                </div>
              )}

              {sending == true && (
                <div
                  style={{
                    alignSelf: "flex-start",
                    background: BRAND.surface,
                    color: BRAND.muted,
                    padding: "10px 14px",
                    borderRadius: "16px 16px 16px 4px",
                    fontSize: "12.5px",
                    fontWeight: 600,
                    border: `1px solid ${BRAND.line}`,
                    display: "inline-flex",
                    alignItems: "center",
                    gap: "8px",
                    boxShadow: "0 2px 8px rgba(20, 36, 63, 0.04)",
                  }}
                >
                  <span>Menü inceleniyor</span>
                  <span style={{ display: "inline-flex", gap: "3px" }}>
                    {[0, 1, 2].map((idx) => (
                      <span
                        key={idx}
                        style={{
                          width: "5.5px",
                          height: "5.5px",
                          borderRadius: "50%",
                          background: idx === 1 ? BRAND.gold : BRAND.blue,
                          animation: `okutyeDotPulse 1.2s ease-in-out ${idx * 0.2}s infinite`,
                        }}
                      />
                    ))}
                  </span>
                </div>
              )}
            </div>

            {/* Alt Mesaj Yazma Barı */}
            <form
              onSubmit={(e) => {
                e.preventDefault()
                sendMessage()
              }}
              style={{
                padding: "10px 12px max(12px, env(safe-area-inset-bottom)) 12px",
                background: BRAND.surface,
                borderTop: `1px solid ${BRAND.line}`,
                display: "flex",
                gap: "8px",
                alignItems: "center",
              }}
            >
              <input
                ref={inputRef}
                type="text"
                className="okutye-chat-input"
                value={input}
                onChange={(e) => setInput(e.target.value)}
                placeholder="Örn: Hafif ve uygun fiyatlı ne önerirsin?"
                disabled={sending == true}
                maxLength={400}
                style={{
                  flex: 1,
                  background: BRAND.bg,
                  color: BRAND.ink,
                  border: `1px solid ${BRAND.lineStrong}`,
                  borderRadius: "999px",
                  padding: "10px 15px",
                  fontSize: "13.5px",
                  outline: "none",
                }}
              />
              <button
                type="submit"
                className="okutye-chat-send"
                disabled={canSend == false}
                style={{
                  background: canSend == true ? BRAND.blue : "#cbd5e1",
                  color: canSend == true ? "#ffffff" : "#64748b",
                  border: "none",
                  borderRadius: "999px",
                  padding: "10px 18px",
                  fontSize: "13.5px",
                  fontWeight: 700,
                  cursor: canSend == true ? "pointer" : "not-allowed",
                  flexShrink: 0,
                  transition: "background 0.14s ease",
                }}
              >
                Gönder
              </button>
            </form>
          </section>
        </div>
      )}
    </>
  )
}
