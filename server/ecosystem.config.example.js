// ecosystem.config.example.js
// Template configuration for PM2 on AWS Ubuntu VM.
// Copy this file to ecosystem.config.js on your server and populate your production secrets.
// DO NOT COMMIT YOUR REAL ecosystem.config.js TO VERSION CONTROL.

module.exports = {
  apps: [{
    name: "anzee-backend",
    script: "./AnzeeBackendAPI",
    cwd: "./publish",
    env: {
      PORT: "5005",
      ASPNETCORE_URLS: "http://0.0.0.0:5005",
      ANZEE_DB_SERVER: "YOUR_SQL_SERVER_HOST",
      ANZEE_DB_NAME: "YOUR_DATABASE_NAME",
      ANZEE_DB_USER: "YOUR_DATABASE_USERNAME",
      ANZEE_DB_PASSWORD: "YOUR_DATABASE_PASSWORD",
      ANZEE_SMTP_HOST: "smtp-relay.brevo.com",
      ANZEE_SMTP_USER: "YOUR_BREVO_SMTP_USER",
      ANZEE_SMTP_KEY: "YOUR_BREVO_SMTP_KEY",
      ANZEE_SMTP_FROM: "notifications@yourdomain.com",
      ANZEE_STRIPE_KEY: "sk_live_YOUR_STRIPE_LIVE_SECRET_KEY",
      ANZEE_STRIPE_PUBLISHABLE_KEY: "pk_live_YOUR_STRIPE_LIVE_PUBLISHABLE_KEY",
      ANZEE_WEBHOOK_SEC: "whsec_YOUR_STRIPE_WEBHOOK_SIGNING_SECRET",
      ANZEE_RSA_PRIVATE_KEY: `-----BEGIN RSA PRIVATE KEY-----
YOUR_RSA_PRIVATE_KEY_PEM_HERE
-----END RSA PRIVATE KEY-----`
    }
  }]
};
