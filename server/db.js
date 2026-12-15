const path = require('path');
require('dotenv').config({ path: path.join(__dirname, '.env') });
const { Pool } = require('pg');

const pool = new Pool({
  host: process.env.DB_URL,
  port: Number(process.env.DB_PORT),
  user: process.env.DB_USER,
  password: process.env.DB_PASSWORD,
  database: process.env.DB_NAME,
  connectionTimeoutMillis: 3000,
});

pool.on('error', (err) => console.error('Loi ket noi DB:', err.message));

async function ping() {
  const result = await pool.query('SELECT 1 AS ok');
  return result.rows[0].ok;
}

module.exports = { pool, ping };
