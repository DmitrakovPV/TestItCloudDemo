import requests
import os

# ================= НАСТРОЙКИ =================
TMS_URL = "https://team-4qo9.testit.software/"
TOKEN = os.environ.get("TMS_TOKEN", "ВАШ_ТОКЕН") 
PROJECT_ID = "d9ae07ef-ad5d-437f-bd4b-8a86e1af0f7a"

# Сопоставление: имя теста (или его часть) -> ID ручного тест-кейса
LINKS_MAP = {
    "TestLoginSuccess": "27", 
    "TestLoginFailure": "27", 
}
# =============================================

def get_all_autotests():
    """Получает список всех автотестов проекта."""
    url = f"{TMS_URL}api/v2/autoTests"
    headers = {"Authorization": f"PrivateToken {TOKEN}"}
    params = {"projectId": PROJECT_ID, "pageSize": 100} 
    
    response = requests.get(url, headers=headers, params=params)
    if response.status_code == 200:
        return response.json()
    else:
        print(f"❌ Ошибка получения списка автотестов: {response.status_code}")
        return []

def link_autotest_to_workitem(autotest_id, workitem_id):
    """Связывает автотест с ручным тест-кейсом."""
    url = f"{TMS_URL}api/v2/autoTests/{autotest_id}/workItems"
    headers = {"Authorization": f"PrivateToken {TOKEN}"}
    
    # ИСПРАВЛЕНИЕ: Поле должно называться "id", а не "workItemId"
    payload = {"id": workitem_id} 
    
    response = requests.post(url, headers=headers, json=payload)
    if response.status_code in [200, 201, 204]:
        print(f"✅ Успешно связан автотест {autotest_id} с ручным тестом {workitem_id}")
    else:
        print(f"❌ Ошибка при связывании: {response.status_code} - {response.text}")

def main():
    print("1. Получаем список всех автотестов из Test IT...")
    autotests = get_all_autotests()
    
    if not autotests:
        print("Автотесты не найдены.")
        return

    print(f"Найдено автотестов: {len(autotests)}")
    print("\n2. Сканируем тесты и ищем совпадения:")
    
    for autotest in autotests:
        name = autotest.get("name", "Без имени")
        autotest_id = autotest.get("id")
        
        for target_name, workitem_id in LINKS_MAP.items():
            if target_name in name:
                print(f" - 🎯 Найдено совпадение по имени '{target_name}' для теста '{name}'")
                link_autotest_to_workitem(autotest_id, workitem_id)

if __name__ == "__main__":
    main()