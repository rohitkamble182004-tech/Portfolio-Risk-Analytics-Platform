/** @jest-environment node */

describe("API base convention", () => {
  const ORIGINAL_ENV = process.env;

  beforeEach(() => {
    jest.resetModules();
    process.env = { ...ORIGINAL_ENV, NEXT_PUBLIC_API_BASE_URL: "http://127.0.0.1:5280" };
  });

  afterEach(() => {
    process.env = ORIGINAL_ENV;
    jest.restoreAllMocks();
  });

  it("portfolioApi.list() resolves to <origin>/api/v1/portfolios for a bare-origin env", async () => {
    const request = jest.fn().mockResolvedValue({ data: [] });
    const create = jest.fn().mockReturnValue({
      interceptors: { request: { use: jest.fn() }, response: { use: jest.fn() } },
      request,
    });

    jest.doMock("axios", () => ({ __esModule: true, default: { create } }));

    await jest.isolateModulesAsync(async () => {
      const { portfolioApi } = await import("../../services/portfolioApi");
      await portfolioApi.list();

      expect(create).toHaveBeenCalledWith(
        expect.objectContaining({ baseURL: "http://127.0.0.1:5280/api/v1" })
      );
      expect(request).toHaveBeenCalledWith(
        expect.objectContaining({ method: "GET", url: "/portfolios" })
      );
      // Full resolved URL = baseURL + path
      const baseURL = (create.mock.calls[0][0] as any).baseURL;
      const path = (request.mock.calls[0][0] as any).url;
      expect(`${baseURL}${path}`).toBe("http://127.0.0.1:5280/api/v1/portfolios");
    });
  });

  it("fails fast in dev/test when NEXT_PUBLIC_API_BASE_URL already includes /api/v1", async () => {
    process.env = { ...ORIGINAL_ENV, NEXT_PUBLIC_API_BASE_URL: "http://127.0.0.1:5280/api/v1" };
    jest.doMock("axios", () => ({
      __esModule: true,
      default: { create: jest.fn(() => ({ interceptors: { request: { use: jest.fn() }, response: { use: jest.fn() } } })) },
    }));

    await expect(
      jest.isolateModulesAsync(async () => {
        await import("../../services/apiClient");
      })
    ).rejects.toThrow(/must be the API origin/);
  });
});
