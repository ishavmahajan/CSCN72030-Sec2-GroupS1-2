/** @type {import('next').NextConfig} */
const nextConfig = {
  allowedDevOrigins: process.env.NEXT_PUBLIC_API_URL
    ? [new URL(process.env.NEXT_PUBLIC_API_URL).hostname]
    : [],
  typescript: {
    ignoreBuildErrors: true,
  },
  images: {
    unoptimized: true,
  },
}

export default nextConfig
