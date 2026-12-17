import { describe, expect, it } from "vitest";
import { formatBytes, safeDateLabel } from "./format";

describe("formatBytes", () => {
  it("formats byte and binary units", () => {
    expect(formatBytes(0)).toBe("0 B");
    expect(formatBytes(1024)).toBe("1.0 KB");
    expect(formatBytes(1024 * 1024)).toBe("1.0 MB");
  });

  it("handles invalid values safely", () => {
    expect(formatBytes(-1)).toBe("—");
    expect(formatBytes(Number.NaN)).toBe("—");
  });
});

describe("safeDateLabel", () => {
  it("handles invalid dates", () => {
    expect(safeDateLabel("not-a-date")).toBe("Unknown date");
  });
});