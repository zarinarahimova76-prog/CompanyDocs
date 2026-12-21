import { http } from './client'
import type {
  Company, CreateCompanyResponse, Department, EmployeeListParams, Invitation, Paged, Role, Team, User,
} from './types'

export const getCompany = async (id: number) => (await http.get<Company>(`/companies/${id}`)).data
export const updateCompany = async (id: number, body: { name: string; description: string | null; allowDocumentComments: boolean }) =>
  (await http.put<Company>(`/companies/${id}`, body)).data
export const createCompany = async (body: { name: string; description: string | null; directorEmail: string }) =>
  (await http.post<CreateCompanyResponse>('/companies', body)).data

export const listDepartments = async () => (await http.get<Department[]>('/departments')).data
export const saveDepartment = async (id: number | null, body: { name: string; description: string | null; headUserId: number | null }) =>
  (id == null ? await http.post<Department>('/departments', body) : await http.put<Department>(`/departments/${id}`, body)).data

export const listTeams = async (departmentId?: number) => (await http.get<Team[]>('/teams', { params: { departmentId } })).data
export const saveTeam = async (id: number | null, body: { departmentId: number; name: string; leadUserId: number | null }) =>
  (id == null ? await http.post<Team>('/teams', body) : await http.put<Team>(`/teams/${id}`, body)).data

export const listEmployees = async (params: EmployeeListParams) => (await http.get<Paged<User>>('/employees', { params })).data
export const getEmployee = async (id: number) => (await http.get<User>(`/employees/${id}`)).data
export const inviteEmployee = async (body: { email: string; role: Role; departmentId: number | null; teamId: number | null }) =>
  (await http.post<Invitation>('/employees/invite', body)).data
export const updateEmployee = async (id: number, body: { fullName: string; position: string | null; departmentId: number | null; teamId: number | null }) =>
  (await http.put<User>(`/employees/${id}`, body)).data
export const changeRole = async (id: number, role: Role) => (await http.patch<User>(`/employees/${id}/role`, { role })).data
export const setBlocked = async (id: number, blocked: boolean) => { await http.post(`/employees/${id}/${blocked ? 'block' : 'unblock'}`) }
export const dismissEmployee = async (id: number) => { await http.delete(`/employees/${id}`) }
