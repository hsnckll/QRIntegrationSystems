import { defineConfig, loadEnv } from "vite"
import tailwindcss from "@tailwindcss/vite"
import { resolve } from "node:path"

function attachAdminRoutes(middlewares) {
  middlewares.use((req, res, next) => {
    const rawUrl = req.url || ""
    const qIndex = rawUrl.indexOf("?")
    const pathname = (qIndex >= 0 ? rawUrl.slice(0, qIndex) : rawUrl).toLowerCase()
    const query = qIndex >= 0 ? rawUrl.slice(qIndex) : ""

    if (pathname === "/admin" || pathname === "/admin/") {
      res.statusCode = 302
      res.setHeader("Location", "/yonetim" + query)
      res.end()
      return
    }
    if (pathname === "/admin/giris" || pathname === "/admin/giris/") {
      res.statusCode = 302
      res.setHeader("Location", "/yonetim/giris" + query)
      res.end()
      return
    }
    if (pathname === "/yonetim" || pathname === "/yonetim/") {
      req.url = "/superadmin.html" + query
    } else if (pathname === "/yonetim/giris" || pathname === "/yonetim/giris/") {
      req.url = "/index.html" + query
    }
    next()
  })
}

const cleanAdminRoutesPlugin = () => ({
  name: "okutye-clean-admin-routes",
  configureServer(server) {
    attachAdminRoutes(server.middlewares)
  },
  configurePreviewServer(server) {
    attachAdminRoutes(server.middlewares)
  },
})

export default defineConfig(({ mode }) => {
  const env = loadEnv(mode, process.cwd(), "")
  return {
    plugins: [tailwindcss(), cleanAdminRoutesPlugin()],
    esbuild: { jsx: "automatic" },
    server: {
      fs: { deny: [".env", ".env.*", "*.{crt,pem}", "**/.git/**", "**/archive/**"] },
      watch: { ignored: ["**/archive/**", "**/outputs/**"] },
      proxy: {
        "/api": {
          target: env.API_PROXY_TARGET || "https://localhost:7168",
          changeOrigin: true,
          secure: false,
        },
        "/uploads": {
          target: env.API_PROXY_TARGET || "https://localhost:7168",
          changeOrigin: true,
          secure: false,
        },
      },
    },
    build: {
      rollupOptions: {
        input: Object.fromEntries(
          ["index", "customer", "superadmin", "menu"].map((name) => [
            name,
            resolve(process.cwd(), name + ".html"),
          ]),
        ),
      },
    },
  }
})
