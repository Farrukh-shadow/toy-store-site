// Демонстрационные товары для разработки интерфейса.
// Когда API работает, каталог и страница товара используют настоящие данные сервера.
// Чтобы изменить демонстрационный товар, редактируй объект с нужным id ниже.

window.DEMO_PRODUCTS = [
    {
        id: 1,
        sku: 'TOY-1001',
        name: 'Мягкий медвежонок',
        category: 'Мягкие игрушки',
        brand: 'SCP Toys',
        ageGroup: '3-5 лет',
        price: 1290,
        discountPercent: 0,
        finalPrice: 1290,
        available: 15,
        rating: 4.8,
        reviewsCount: 12,
        emoji: '🧸',
        images: [],
        description: 'Мягкая игрушка для игр и объятий. Подходит в качестве подарка детям.',
        attributes: [
            { name: 'Материал', value: 'Плюш, полиэстер' },
            { name: 'Высота', value: '25 см' },
            { name: 'Возраст', value: 'От 3 лет' }
        ],
        warehouses: [
            { warehouse: 'Центральный склад', free: 10 },
            { warehouse: 'Склад № 2', free: 5 }
        ],
        reviews: [
            { id: 101, author: 'Мария', rating: 5, text: 'Очень мягкий и приятный медвежонок.', createdAt: '2026-11-20' },
            { id: 102, author: 'Илья', rating: 4, text: 'Хорошая игрушка, соответствует описанию.', createdAt: '2026-11-14' }
        ]
    },
    {
        id: 2,
        sku: 'TOY-1002',
        name: 'Конструктор «Космическая станция»',
        category: 'Аксессуары',
        brand: 'Space Kids',
        ageGroup: '6-8 лет',
        price: 3990,
        discountPercent: 13,
        finalPrice: 3490,
        available: 8,
        rating: 4.9,
        reviewsCount: 24,
        emoji: '🚀',
        images: [],
        description: 'Набор деталей для сборки космической станции. Помогает развивать воображение и мелкую моторику.',
        attributes: [
            { name: 'Количество деталей', value: '420' },
            { name: 'Материал', value: 'Пластик' },
            { name: 'Возраст', value: 'От 6 лет' }
        ],
        warehouses: [
            { warehouse: 'Центральный склад', free: 8 }
        ],
        reviews: [
            { id: 201, author: 'Артём', rating: 5, text: 'Интересный набор, детали хорошо соединяются.', createdAt: '2026-11-18' }
        ]
    },
    {
        id: 3,
        sku: 'TOY-1003',
        name: 'Гоночная машинка',
        category: 'Коллекционные фигурки',
        brand: 'Speed',
        ageGroup: '3-5 лет',
        price: 990,
        discountPercent: 0,
        finalPrice: 990,
        available: 23,
        rating: 4.7,
        reviewsCount: 8,
        emoji: '🏎️',
        images: [],
        description: 'Компактная игрушечная машинка для сюжетных и гоночных игр.',
        attributes: [
            { name: 'Материал', value: 'Металл и пластик' },
            { name: 'Длина', value: '12 см' },
            { name: 'Возраст', value: 'От 3 лет' }
        ],
        warehouses: [
            { warehouse: 'Центральный склад', free: 15 },
            { warehouse: 'Склад № 2', free: 8 }
        ],
        reviews: []
    },
    {
        id: 4,
        sku: 'TOY-1004',
        name: 'Кукла в розовом платье',
        category: 'Коллекционные фигурки',
        brand: 'SCP Toys',
        ageGroup: '6-8 лет',
        price: 2190,
        discountPercent: 9,
        finalPrice: 1990,
        available: 5,
        rating: 4.6,
        reviewsCount: 17,
        emoji: '🎎',
        imageUrl: 'images/products/doll-pink.jpg',
        images: ['images/products/doll-pink.jpg'],
        description: 'Декоративная кукла с золотистыми волосами, голубыми глазами и розовым нарядом. Подойдёт для коллекции и сюжетных игр.',
        attributes: [
            { name: 'Материал', value: 'Текстиль, пластик' },
            { name: 'Высота', value: '20 см' },
            { name: 'Цвет', value: 'Розовый, золотистый' },
            { name: 'Возраст', value: 'От 6 лет' }
        ],
        warehouses: [
            { warehouse: 'Центральный склад', free: 3 },
            { warehouse: 'Склад № 2', free: 2 }
        ],
        reviews: [
            { id: 401, author: 'Анна', rating: 5, text: 'Очень милая кукла, аккуратные детали и красивое платье.', createdAt: '2026-12-02' },
            { id: 402, author: 'Екатерина', rating: 4, text: 'Понравилась, размер соответствует описанию.', createdAt: '2026-11-26' }
        ]
    },
    {
        id: 5,
        sku: 'TOY-1005',
        name: 'Набор развивающих кубиков',
        category: 'Аксессуары',
        brand: 'SCP Toys',
        ageGroup: '1-3 года',
        price: 1490,
        discountPercent: 0,
        finalPrice: 1490,
        available: 0,
        rating: null,
        reviewsCount: 0,
        emoji: '🧩',
        images: [],
        description: 'Набор ярких кубиков для первых игр и знакомства с формами.',
        attributes: [
            { name: 'Количество', value: '12 кубиков' },
            { name: 'Материал', value: 'Безопасный пластик' },
            { name: 'Возраст', value: 'От 1 года' }
        ],
        warehouses: [
            { warehouse: 'Центральный склад', free: 0 }
        ],
        reviews: []
    },
    {
        id: 6,
        sku: 'TOY-1006',
        name: 'Настольная игра «Приключения»',
        category: 'Аксессуары',
        brand: 'Fun Games',
        ageGroup: '8-12 лет',
        price: 1790,
        discountPercent: 11,
        finalPrice: 1590,
        available: 12,
        rating: 4.9,
        reviewsCount: 31,
        emoji: '🎲',
        images: [],
        description: 'Семейная настольная игра с заданиями и приключенческими испытаниями.',
        attributes: [
            { name: 'Количество игроков', value: '2-4' },
            { name: 'Продолжительность', value: '30-45 минут' },
            { name: 'Возраст', value: 'От 8 лет' }
        ],
        warehouses: [
            { warehouse: 'Центральный склад', free: 12 }
        ],
        reviews: [
            { id: 601, author: 'Денис', rating: 5, text: 'Играем всей семьёй, очень понравилась.', createdAt: '2026-11-30' }
        ]
    },
    {
        id: 7,
        sku: 'TOY-1007',
        name: 'Плюшевый зайчик',
        category: 'Мягкие игрушки',
        brand: 'SCP Toys',
        ageGroup: '3-5 лет',
        price: 890,
        discountPercent: 0,
        finalPrice: 890,
        available: 19,
        rating: 4.5,
        reviewsCount: 6,
        emoji: '🐰',
        images: [],
        description: 'Небольшая мягкая игрушка с приятной на ощупь тканью.',
        attributes: [
            { name: 'Материал', value: 'Плюш' },
            { name: 'Высота', value: '18 см' },
            { name: 'Возраст', value: 'От 3 лет' }
        ],
        warehouses: [
            { warehouse: 'Центральный склад', free: 19 }
        ],
        reviews: []
    },
    {
        id: 8,
        sku: 'TOY-1008',
        name: 'Робот-трансформер',
        category: 'Коллекционные фигурки',
        brand: 'Space Kids',
        ageGroup: '6-8 лет',
        price: 2990,
        discountPercent: 10,
        finalPrice: 2690,
        available: 4,
        rating: 4.8,
        reviewsCount: 15,
        emoji: '🤖',
        images: [],
        description: 'Игрушка-трансформер, которую можно менять из робота в машинку.',
        attributes: [
            { name: 'Материал', value: 'Пластик' },
            { name: 'Высота', value: '16 см' },
            { name: 'Возраст', value: 'От 6 лет' }
        ],
        warehouses: [
            { warehouse: 'Центральный склад', free: 4 }
        ],
        reviews: []
    }
];
