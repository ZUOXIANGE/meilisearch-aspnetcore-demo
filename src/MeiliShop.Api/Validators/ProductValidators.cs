using FluentValidation;
using MeiliShop.Api.Contracts;
using MeiliShop.Application.Common;

namespace MeiliShop.Api.Validators;

public sealed class CreateProductRequestValidator : AbstractValidator<CreateProductRequest>
{
    public CreateProductRequestValidator()
    {
        RuleFor(x => x.Sku)
            .NotEmpty().WithMessage("SKU 不能为空")
            .MaximumLength(64).WithMessage("SKU 最长 64 位")
            .Matches("^[A-Za-z0-9_-]+$").WithMessage("SKU 只能包含字母、数字、- 与 _");

        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("商品名称不能为空")
            .MinimumLength(2).WithMessage("商品名称至少 2 个字符")
            .MaximumLength(120).WithMessage("商品名称最长 120 个字符");

        RuleFor(x => x.Subtitle).MaximumLength(200);
        RuleFor(x => x.Brand).NotEmpty().MaximumLength(64);
        RuleFor(x => x.CategoryId).NotEmpty().WithMessage("类目不能为空");
        RuleFor(x => x.Description).MaximumLength(2000);

        RuleFor(x => x.Price)
            .GreaterThan(0).WithMessage("价格必须大于 0")
            .LessThanOrEqualTo(10_000_000).WithMessage("价格超出上限");

        RuleFor(x => x.Stock).GreaterThanOrEqualTo(0).WithMessage("库存不能为负数");
        RuleFor(x => x.Sales).GreaterThanOrEqualTo(0).WithMessage("销量不能为负数");

        RuleFor(x => x.Rating)
            .InclusiveBetween(0, 5).WithMessage("评分必须在 0~5 之间");

        RuleFor(x => x.Tags)
            .Must(tags => tags is null || tags.Length <= 10)
            .WithMessage("标签最多 10 个");

        RuleForEach(x => x.Tags)
            .MaximumLength(20).WithMessage("单个标签最长 20 个字符");
    }
}

public sealed class UpdateProductRequestValidator : AbstractValidator<UpdateProductRequest>
{
    public UpdateProductRequestValidator()
    {
        RuleFor(x => x.Sku)
            .NotEmpty().WithMessage("SKU 不能为空")
            .MaximumLength(64).WithMessage("SKU 最长 64 位")
            .Matches("^[A-Za-z0-9_-]+$").WithMessage("SKU 只能包含字母、数字、- 与 _");

        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("商品名称不能为空")
            .MinimumLength(2).WithMessage("商品名称至少 2 个字符")
            .MaximumLength(120).WithMessage("商品名称最长 120 个字符");

        RuleFor(x => x.Subtitle).MaximumLength(200);
        RuleFor(x => x.Brand).NotEmpty().MaximumLength(64);
        RuleFor(x => x.CategoryId).NotEmpty().WithMessage("类目不能为空");
        RuleFor(x => x.Description).MaximumLength(2000);

        RuleFor(x => x.Price)
            .GreaterThan(0).WithMessage("价格必须大于 0")
            .LessThanOrEqualTo(10_000_000).WithMessage("价格超出上限");

        RuleFor(x => x.Stock).GreaterThanOrEqualTo(0).WithMessage("库存不能为负数");
        RuleFor(x => x.Sales).GreaterThanOrEqualTo(0).WithMessage("销量不能为负数");

        RuleFor(x => x.Rating)
            .InclusiveBetween(0, 5).WithMessage("评分必须在 0~5 之间");

        RuleFor(x => x.Tags)
            .Must(tags => tags is null || tags.Length <= 10)
            .WithMessage("标签最多 10 个");

        RuleForEach(x => x.Tags)
            .MaximumLength(20).WithMessage("单个标签最长 20 个字符");
    }
}

internal static class ValidationExtensions
{
    /// <summary>
    /// 校验失败 → 统一异常（业务码 40001 + 字段级错误）。
    /// 不要让它冒成 400：全 200 契约下，参数错误也是业务码。
    /// </summary>
    public static async Task ValidateOrThrowAsync<T>(
        this IValidator<T> validator,
        T instance,
        CancellationToken cancellationToken)
    {
        var result = await validator.ValidateAsync(instance, cancellationToken);
        if (result.IsValid)
        {
            return;
        }

        var errors = result.Errors
            .GroupBy(error => string.IsNullOrEmpty(error.PropertyName) ? "_" : error.PropertyName)
            .ToDictionary(
                group => group.Key,
                group => group.Select(error => error.ErrorMessage).Distinct().ToArray());

        throw BusinessException.Validation(errors);
    }
}
