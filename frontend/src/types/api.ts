// Names and shapes match the backend contracts in src/ShopMate.Server/Contracts (see docs/FRONTEND-API.md).

/** yyyy-MM-dd business date in the shop time zone. */
export type IsoDate = string;
/** UTC ISO 8601 timestamp. */
export type IsoDateTime = string;

export type Role = 'ADMIN' | 'SHOPKEEPER' | 'STAFF' | 'CUSTOMER';
export type CustomerStatus = 'ACTIVE' | 'BLOCKED' | 'INACTIVE';
export type MeasurementUnit = 'KG' | 'GRAM' | 'LITRE' | 'PIECE' | 'PACKET';
export type SaleStatus = 'UNPAID' | 'PARTIALLY_PAID' | 'PAID';
export type DueStatus = 'PAID' | 'UPCOMING' | 'DUE_SOON' | 'OVERDUE';
export type PaymentMethod = 'CASH' | 'UPI';
export type NotificationType = 'SALE_RECORDED' | 'PAYMENT_RECORDED' | 'DUE_SOON' | 'OVERDUE' | 'SALE_CORRECTED' | 'PAYMENT_REVERSED';
export type ReportFormat = 'pdf' | 'xlsx';
export type ReportKind = 'all' | 'sales' | 'payments' | 'outstanding' | 'overdue';

export const MEASUREMENT_UNITS: readonly MeasurementUnit[] = ['KG', 'GRAM', 'LITRE', 'PIECE', 'PACKET'];
export const PAYMENT_METHODS: readonly PaymentMethod[] = ['CASH', 'UPI'];

export interface LoginRequest {
  email: string;
  password: string;
}

export interface LoginResponse {
  accessToken: string;
  tokenType: 'Bearer';
  expiresAt: IsoDateTime;
  role: Role;
  mustChangePassword: boolean;
}

export interface UserResponse {
  id: number;
  fullName: string;
  email: string;
  role: Role;
  isActive: boolean;
  createdAt: IsoDateTime;
  isLockedOut: boolean;
  mustChangePassword: boolean;
}

export interface ChangePasswordRequest {
  currentPassword: string;
  newPassword: string;
}

export interface ResetPasswordRequest {
  newPassword: string;
}

export interface CreateUserRequest {
  fullName: string;
  email: string;
  password: string;
}

export interface ShopDetailsRequest {
  name: string;
  address?: string | null;
  phone?: string | null;
}

export interface UpdateUserProfileRequest {
  fullName: string;
  email: string;
}

export interface ShopResponse {
  shopId: number;
  name: string;
  address: string | null;
  phone: string | null;
  timeZone: string;
  initializedAt: IsoDateTime;
  initializedOn: IsoDate;
}

export interface CreateCustomerRequest {
  name: string;
  phone: string;
  creditLimit: number;
  email: string;
  password: string;
}

export interface UpdateCustomerRequest {
  name: string;
  phone: string;
}

export interface CustomerResponse {
  customerId: number;
  name: string;
  phone: string;
  creditLimit: number;
  outstanding: number;
  availableCredit: number;
  status: CustomerStatus;
  hasLoginAccount: boolean;
  createdAt: IsoDateTime;
}

export interface Paged<T> {
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
  items: T[];
}

export type CustomerSearchResponse = Paged<CustomerResponse>;

export interface CreditLimitHistoryItem {
  id: number;
  previousCreditLimit: number | null;
  newCreditLimit: number;
  changedByUserId: number;
  changedByName: string;
  changedAt: IsoDateTime;
}

export interface CreditLimitHistoryResponse extends Paged<CreditLimitHistoryItem> {
  customerId: number;
}

export interface SaveProductRequest {
  name: string;
  sellingPrice: number;
  unit: MeasurementUnit;
}

export interface ProductResponse {
  productId: number;
  name: string;
  unit: MeasurementUnit;
  sellingPrice: number;
  isActive: boolean;
  createdAt: IsoDateTime;
  updatedAt: IsoDateTime | null;
}

export interface CreateSaleRequest {
  customerId: number;
  items: { productId: number; quantity: number }[];
}

export interface SaleItemResponse {
  productId: number;
  productName: string;
  unit: MeasurementUnit;
  unitPrice: number;
  quantity: number;
  lineTotal: number;
}

export interface SaleAllocationResponse {
  paymentId: number;
  paymentDate: IsoDate;
  method: PaymentMethod;
  amount: number;
  /** The payment was reversed: the allocation is history only and no longer counts as paid. */
  isReversed: boolean;
}

export interface RecordedSaleResponse {
  saleId: number;
  customerId: number;
  saleDate: IsoDate;
  dueDate: IsoDate;
  totalAmount: number;
  status: SaleStatus;
  items: SaleItemResponse[];
  customerOutstanding: number;
  customerAvailableCredit: number;
}

export interface SaleSummaryResponse {
  saleId: number;
  customerId: number;
  saleDate: IsoDate;
  dueDate: IsoDate;
  totalAmount: number;
  paidAmount: number;
  outstandingAmount: number;
  status: SaleStatus;
  isOverdue: boolean;
  /** Number of corrections; also the expectedCorrectionCount for the next correction. */
  correctionCount: number;
}

export interface SaleDetailResponse extends SaleSummaryResponse {
  items: SaleItemResponse[];
  allocations: SaleAllocationResponse[];
}

export interface CorrectSaleRequest {
  expectedCorrectionCount: number;
  reason: string;
  /** unitPrice is an explicit price correction; omit it to keep the original (or, for a new product, the catalogue) price. */
  items: { productId: number; quantity: number; unitPrice?: number }[];
}

export interface SaleCorrectionResultResponse {
  correctionId: number;
  previousTotal: number;
  newTotal: number;
  customerOutstanding: number;
  customerAvailableCredit: number;
  sale: SaleDetailResponse;
  message: string;
}

export interface SaleCorrectionResponse {
  correctionId: number;
  correctedAt: IsoDateTime;
  correctedByUserId: number;
  correctedByName: string;
  reason: string;
  previousTotal: number;
  newTotal: number;
  paidAmount: number;
  previousItems: SaleItemResponse[];
  newItems: SaleItemResponse[];
}

export interface RecordPaymentRequest {
  customerId: number;
  amount: number;
  method: PaymentMethod;
  paymentDate?: IsoDate;
}

export interface PaymentAllocationResponse {
  saleId: number;
  amount: number;
}

export interface RecordedPaymentResponse {
  paymentId: number;
  customerId: number;
  amount: number;
  method: PaymentMethod;
  paymentDate: IsoDate;
  outstandingAfterPayment: number;
  allocations: PaymentAllocationResponse[];
  message: string;
}

export interface PaymentResponse {
  paymentId: number;
  amount: number;
  method: PaymentMethod;
  paymentDate: IsoDate;
  recordedAt: IsoDateTime;
  allocations: PaymentAllocationResponse[];
  /** Reversed payments stay in the history (with their allocations) but no longer count as paid. */
  isReversed: boolean;
  reversedAt: IsoDateTime | null;
  reversalReason: string | null;
}

export interface ReversePaymentRequest {
  reason: string;
}

export interface RestoredAllocationResponse {
  saleId: number;
  amount: number;
  saleStatus: SaleStatus;
  saleOutstanding: number;
}

export interface ReversedPaymentResponse {
  paymentId: number;
  customerId: number;
  amount: number;
  method: PaymentMethod;
  paymentDate: IsoDate;
  reversedAt: IsoDateTime;
  reversalReason: string;
  outstandingAfterReversal: number;
  restoredAllocations: RestoredAllocationResponse[];
  message: string;
}

export interface LedgerResponse {
  customerId: number;
  name: string;
  phone: string;
  status: CustomerStatus;
  creditLimit: number;
  outstanding: number;
  availableCredit: number;
  overdueAmount: number;
  asOf: IsoDate;
  purchases: SaleDetailResponse[];
  payments: PaymentResponse[];
}

export interface DueItemResponse {
  saleId: number;
  saleDate: IsoDate;
  dueDate: IsoDate;
  totalAmount: number;
  paidAmount: number;
  outstandingAmount: number;
  status: SaleStatus;
  dueStatus: DueStatus;
  daysUntilDue: number;
}

export interface DuesResponse {
  customerId: number;
  asOf: IsoDate;
  totalOutstanding: number;
  overdueAmount: number;
  dueSoonAmount: number;
  sales: DueItemResponse[];
}

export interface NotificationResponse {
  notificationId: number;
  type: NotificationType;
  message: string;
  saleId: number | null;
  paymentId: number | null;
  isRead: boolean;
  createdAt: IsoDateTime;
  readAt: IsoDateTime | null;
}

export interface MarkAllReadResponse {
  markedAsRead: number;
}

export interface ReportSummary {
  from: IsoDate;
  to: IsoDate;
  asOf: IsoDate;
  totalSales: number;
  salesCount: number;
  paymentsReceived: number;
  paymentsCount: number;
  cashReceived: number;
  upiReceived: number;
  totalOutstanding: number;
  overdueOutstanding: number;
  overdueSalesCount: number;
  customersWithOverdue: number;
}

export interface SalesReportRow {
  saleId: number;
  saleDate: IsoDate;
  dueDate: IsoDate;
  customerId: number;
  customerName: string;
  totalAmount: number;
  paidAmount: number;
  outstandingAmount: number;
  status: SaleStatus;
}

export interface PaymentReportRow {
  paymentId: number;
  paymentDate: IsoDate;
  customerId: number;
  customerName: string;
  method: PaymentMethod;
  amount: number;
  /** Listed for traceability but never counted in any total. */
  isReversed: boolean;
}

export interface OutstandingReportRow {
  customerId: number;
  customerName: string;
  phone: string;
  status: CustomerStatus;
  creditLimit: number;
  outstanding: number;
  availableCredit: number;
  overdueAmount: number;
}

export interface OverdueReportRow {
  saleId: number;
  customerId: number;
  customerName: string;
  phone: string;
  saleDate: IsoDate;
  dueDate: IsoDate;
  daysOverdue: number;
  totalAmount: number;
  paidAmount: number;
  outstandingAmount: number;
}

export interface ReportBundle {
  shopName: string | null;
  summary: ReportSummary;
  sales: SalesReportRow[];
  payments: PaymentReportRow[];
  outstanding: OutstandingReportRow[];
  overdue: OverdueReportRow[];
  salesTotal: number;
  salesPaidTotal: number;
  salesOutstandingTotal: number;
  paymentsTotal: number;
  cashTotal: number;
  upiTotal: number;
  outstandingTotal: number;
  outstandingOverdueTotal: number;
  overdueTotal: number;
  generatedAtUtc: IsoDateTime;
  timeZoneId: string;
}

export interface DateRange {
  from?: IsoDate;
  to?: IsoDate;
}

/** RFC 9457 ProblemDetails returned by every error response. */
export interface ProblemDetails {
  type?: string;
  title?: string;
  status?: number;
  detail?: string;
  traceId?: string;
  code?: string;
  errors?: Record<string, string[]>;
}
