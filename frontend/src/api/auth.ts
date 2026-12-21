import axios from 'axios'
import { http } from './client'
import { toApiError } from './errors'
import type { AuthResponse, User } from './types'

const base = import.meta.env.VITE_API_BASE_URL ?? '/api'

export async function login(email: string, password: string): Promise<AuthResponse> {
  try {
    return (await axios.post<AuthResponse>(`${base}/auth/login`, { email, password })).data
  } catch (e) {
    throw await toApiError(e)
  }
}

export async function logout(refreshToken: string): Promise<void> {
  await http.post('/auth/logout', { refreshToken })
}

export async function me(): Promise<User> {
  return (await http.get<User>('/auth/me')).data
}
