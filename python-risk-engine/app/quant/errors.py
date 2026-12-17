"""Caller-safe error types for the quantitative engine."""

from __future__ import annotations


class QuantValidationError(ValueError):
    """Invalid input shape or value; maps to gRPC INVALID_ARGUMENT."""


class InsufficientDataError(ValueError):
    """Valid shape, too few observations; maps to gRPC FAILED_PRECONDITION."""
