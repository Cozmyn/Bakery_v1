# AI Advisor Build Fix 001

## Issue

During Docker backend publish, the C# compiler reported:

```text
Services/AIRunFeatureSnapshotService.cs(295,35): error CS0173
Services/AIRunFeatureSnapshotService.cs(297,29): error CS0173
```

The conditional expressions returned `null` in one branch and `decimal` in the other while using `var`, so the compiler could not infer the target nullable type.

## Fix

Updated `AIRunFeatureSnapshotService.cs` to explicitly type these values as nullable decimals:

```csharp
decimal? packagingRejectRate = ...;
decimal? defectRatePct = ...;
```

## Scope

This is a compile fix only. It does not change AI Advisor behavior or the advisory-only safety boundary.
