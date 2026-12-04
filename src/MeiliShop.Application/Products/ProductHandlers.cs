using MeiliShop.Application.Abstractions;
using MeiliShop.Application.Common;
using MeiliShop.Application.Search;
using MeiliShop.Domain;
using MeiliShop.Domain.Products;

namespace MeiliShop.Application.Products;

public sealed record CreateProductCommand(ProductDraft Draft);

/// <summary>
/// 创建商品：主库落库 → 投递索引同步。
/// 顺序不可颠倒：先写索引后写库，一旦提交失败就会留下「幽灵文档」（搜得到、点不进）。
/// </summary>
public sealed class CreateProductHandler(
    IProductRepository repository,
    IProductSearchIndex searchIndex,
    IIndexSyncQueue syncQueue)
{
    public async Task<Product> HandleAsync(CreateProductCommand command, bool syncIndex, CancellationToken cancellationToken)
    {
        if (await repository.SkuExistsAsync(command.Draft.Sku, excludeProductId: null, cancellationToken))
        {
            throw new BusinessException(BizCodes.SkuDuplicated, $"SKU 已存在：{command.Draft.Sku}");
        }

        Product product;
        try
        {
            product = Product.Create(command.Draft);
        }
        catch (DomainException exception)
        {
            throw exception.ToBusinessException();
        }

        repository.Add(product);
        await repository.SaveChangesAsync(cancellationToken);

        var document = product.ToDocument();
        if (syncIndex)
        {
            // 演示/强一致路径：等待引擎任务完成再返回，代价是接口耗时随索引压力上升
            await searchIndex.IndexDocumentsAsync([document], cancellationToken);
        }
        else
        {
            await syncQueue.EnqueueAsync(new UpsertDocumentsJob([document]), cancellationToken);
        }

        return product;
    }
}

public sealed record UpdateProductCommand(string ProductId, ProductDraft Draft);

public sealed class UpdateProductHandler(
    IProductRepository repository,
    IProductSearchIndex searchIndex,
    IIndexSyncQueue syncQueue)
{
    public async Task<Product> HandleAsync(UpdateProductCommand command, bool syncIndex, CancellationToken cancellationToken)
    {
        var product = await repository.FindByIdAsync(command.ProductId, cancellationToken)
                      ?? throw BusinessException.NotFound($"商品不存在：{command.ProductId}");

        if (!string.Equals(product.Sku, command.Draft.Sku, StringComparison.Ordinal)
            && await repository.SkuExistsAsync(command.Draft.Sku, excludeProductId: product.Id, cancellationToken))
        {
            throw new BusinessException(BizCodes.SkuDuplicated, $"SKU 已存在：{command.Draft.Sku}");
        }

        try
        {
            product.Update(command.Draft);
        }
        catch (DomainException exception)
        {
            throw exception.ToBusinessException();
        }

        await repository.SaveChangesAsync(cancellationToken);

        var document = product.ToDocument();
        if (syncIndex)
        {
            await searchIndex.IndexDocumentsAsync([document], cancellationToken);
        }
        else
        {
            await syncQueue.EnqueueAsync(new UpsertDocumentsJob([document]), cancellationToken);
        }

        return product;
    }
}

public sealed record DeleteProductCommand(string ProductId);

public sealed class DeleteProductHandler(
    IProductRepository repository,
    IProductSearchIndex searchIndex,
    IIndexSyncQueue syncQueue)
{
    public async Task HandleAsync(DeleteProductCommand command, bool syncIndex, CancellationToken cancellationToken)
    {
        var product = await repository.FindByIdAsync(command.ProductId, cancellationToken)
                      ?? throw BusinessException.NotFound($"商品不存在：{command.ProductId}");

        repository.Remove(product);
        await repository.SaveChangesAsync(cancellationToken);

        if (syncIndex)
        {
            await searchIndex.DeleteDocumentsAsync([product.Id], cancellationToken);
        }
        else
        {
            await syncQueue.EnqueueAsync(new DeleteDocumentsJob([product.Id]), cancellationToken);
        }
    }
}

/// <summary>
/// 全量重建索引。走「写新索引 → swap → 删旧索引」，
/// 不使用 deleteAllDocuments，避免重建期间搜索结果为空。
/// </summary>
public sealed class ReindexProductsHandler(
    IProductRepository repository,
    IProductSearchIndex searchIndex)
{
    public async Task<int> HandleAsync(CancellationToken cancellationToken)
    {
        var products = await repository.GetAllAsync(cancellationToken);
        var documents = products.Select(p => p.ToDocument()).ToArray();

        await searchIndex.RebuildAsync(documents, cancellationToken);

        return documents.Length;
    }
}
