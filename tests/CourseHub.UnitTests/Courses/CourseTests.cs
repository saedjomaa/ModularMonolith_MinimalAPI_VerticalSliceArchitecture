using CourseHub.Courses.Domain;

namespace CourseHub.UnitTests.Courses;

public sealed class CourseTests
{
    private static readonly Guid Owner = Guid.NewGuid();
    private static readonly Guid OtherInstructor = Guid.NewGuid();

    private static Course NewCourse(decimal? price = 100m, int capacity = 10) =>
        Course.Create(Owner, "Clean Architecture", "A course", price, capacity, TestClock.Now).Value;

    [Fact]
    public void Create_WithValidDetails_HasAllFields() // CRS-01
    {
        var course = NewCourse();

        course.Title.ShouldBe("Clean Architecture");
        course.Description.ShouldBe("A course");
        course.InstructorId.ShouldBe(Owner);
        course.Price.ShouldBe(100m);
        course.Capacity.ShouldBe(10);
    }

    [Fact]
    public void Create_NewCourse_IsDraft() // CRS-02
    {
        var course = NewCourse();

        course.Status.ShouldBe(CourseStatus.Draft);
        course.IsPublished.ShouldBeFalse();
    }

    [Fact]
    public void Create_WithoutInstructor_Fails() // CRS-03
    {
        var result = Course.Create(Guid.Empty, "Title", null, 10m, 5, TestClock.Now);

        result.Error.Code.ShouldBe(CourseErrors.InstructorRequired.Code);
    }

    [Fact]
    public void Publish_WithoutPrice_Fails() // CRS-03
    {
        var course = NewCourse(price: null);

        course.Publish(Owner, TestClock.Now).Error.Code.ShouldBe(CourseErrors.PriceRequired.Code);
        course.IsPublished.ShouldBeFalse();
    }

    [Fact]
    public void Publish_WithPrice_IsPublished() // CRS-02, CRS-03
    {
        var course = NewCourse();

        course.Publish(Owner, TestClock.Now).IsSuccess.ShouldBeTrue();

        course.Status.ShouldBe(CourseStatus.Published);
        course.PublishedAt.ShouldBe(TestClock.Now);
    }

    [Fact]
    public void Publish_Twice_Fails()
    {
        var course = NewCourse();
        course.Publish(Owner, TestClock.Now);

        course.Publish(Owner, TestClock.Now).Error.Code.ShouldBe(CourseErrors.AlreadyPublished.Code);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(Course.MaxCapacity + 1)]
    public void Create_WithInvalidCapacity_Fails(int capacity) // CRS-04
    {
        var result = Course.Create(Owner, "Title", null, 10m, capacity, TestClock.Now);

        result.Error.Code.ShouldBe(CourseErrors.InvalidCapacity.Code);
    }

    [Fact]
    public void Update_ByAnotherInstructor_Fails() // CRS-05
    {
        var course = NewCourse();

        course.Update(OtherInstructor, "New", null, 50m, 10).Error.Code.ShouldBe(CourseErrors.NotOwner.Code);
        course.Title.ShouldBe("Clean Architecture");
    }

    [Fact]
    public void Publish_ByAnotherInstructor_Fails() // CRS-05
    {
        var course = NewCourse();

        course.Publish(OtherInstructor, TestClock.Now).Error.Code.ShouldBe(CourseErrors.NotOwner.Code);
    }

    [Fact]
    public void IsVisibleTo_Draft_OnlyOwner() // CRS-06
    {
        var course = NewCourse();

        course.IsVisibleTo(Owner).ShouldBeTrue();
        course.IsVisibleTo(OtherInstructor).ShouldBeFalse();
        course.IsVisibleTo(null).ShouldBeFalse();
    }

    [Fact]
    public void IsVisibleTo_Published_Everyone() // CRS-06
    {
        var course = NewCourse();
        course.Publish(Owner, TestClock.Now);

        course.IsVisibleTo(OtherInstructor).ShouldBeTrue();
        course.IsVisibleTo(null).ShouldBeTrue();
    }

    [Theory]
    [InlineData("0")]
    [InlineData("0.009")]
    [InlineData("1000000.01")]
    public void Create_WithPriceOutOfRange_Fails(string price) // CRS-07
    {
        var result = Course.Create(Owner, "Title", null, decimal.Parse(price, System.Globalization.CultureInfo.InvariantCulture), 5, TestClock.Now);

        result.Error.Code.ShouldBe(CourseErrors.InvalidPrice.Code);
    }

    [Fact]
    public void Create_Price_IsRoundedToTwoDecimals() // CRS-07
    {
        NewCourse(price: 10.555m).Price.ShouldBe(10.56m);
    }

    [Fact]
    public void Update_PublishedCourse_CanChangeDetails() // CRS-08
    {
        var course = NewCourse();
        course.Publish(Owner, TestClock.Now);

        course.Update(Owner, "New title", "New", 150m, 20).IsSuccess.ShouldBeTrue();

        course.Title.ShouldBe("New title");
        course.Price.ShouldBe(150m);
        course.Capacity.ShouldBe(20);
    }

    [Fact]
    public void Update_PublishedCourse_CannotRemovePrice() // CRS-08, CRS-03
    {
        var course = NewCourse();
        course.Publish(Owner, TestClock.Now);

        course.Update(Owner, "Title", null, null, 10).Error.Code.ShouldBe(CourseErrors.PriceRequired.Code);
        course.Price.ShouldBe(100m);
    }

    [Fact]
    public void Update_CapacityChanged_RaisesEvent() // CRS-08 → Enrollment syncs seats
    {
        var course = NewCourse(capacity: 10);

        course.Update(Owner, "Title", null, 100m, 15);

        var raised = course.DomainEvents.OfType<CourseCapacityChangedDomainEvent>().ShouldHaveSingleItem();
        raised.Capacity.ShouldBe(15);
    }

    [Fact]
    public void Update_SameCapacity_RaisesNoEvent() // CRS-08
    {
        var course = NewCourse(capacity: 10);

        course.Update(Owner, "Other title", null, 100m, 10);

        course.DomainEvents.ShouldBeEmpty();
    }
}
