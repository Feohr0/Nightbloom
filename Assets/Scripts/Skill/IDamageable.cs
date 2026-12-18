/// <summary>
/// Hasar alabilen her şeyin (düşman, kırılabilir obje vb.) uygulaması gereken arayüz.
/// EnemyController'a: "public class EnemyController : MonoBehaviour, IDamageable" ekleyip
/// TakeDamage içinden mevcut hasar metoduna yönlendir.
/// </summary>
public interface IDamageable
{
    void TakeDamage(float amount);
}
