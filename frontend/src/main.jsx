import React from 'react'
import ReactDOM from 'react-dom/client'
import App from './App.jsx'
import { CouponProvider } from './context/CouponContext.jsx'
import './index.css'

ReactDOM.createRoot(document.getElementById('root')).render(
  <React.StrictMode>
    <CouponProvider>
      <App />
    </CouponProvider>
  </React.StrictMode>
)

if ('serviceWorker' in navigator && import.meta.env.PROD && import.meta.env.VITE_STANDALONE !== 'true') {
  window.addEventListener('load', () => navigator.serviceWorker.register('/sw.js').catch(() => {}))
}
